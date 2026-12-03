#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using ManagedBass;
using NUnit.Framework;
using osu.Framework.Bindables;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Practice.Audio;
using osu.Game.Rulesets.BmsRuleset.IO.ResourceStore;
using osu.Game.Rulesets.BmsRuleset.Media.Audio.Mixing.Pcm;
using osu.Game.Rulesets.BmsRuleset.Media.Audio.Processing;
using osu.Game.Rulesets.BmsRuleset.Media.Audio.Samples;

namespace osu.Game.Rulesets.BmsRuleset.Tests.Audio;

[TestFixture]
[NonParallelizable]
public class BmsBassFixedRatePcmProcessorTest
{
    [OneTimeSetUp]
    public void InitialiseBass()
    {
        if (!Bass.Init(0, 44100, DeviceInitFlags.Default, IntPtr.Zero, IntPtr.Zero))
            Assert.Ignore($"The BASS no-sound device is unavailable: {Bass.LastError}.");
    }

    [OneTimeTearDown]
    public void FreeBass() => Bass.Free();

    [Test]
    public async Task UnreadableDeclaredEncodingFallsBackToPlayableStem()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"bmson-fallback-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            File.WriteAllText(Path.Combine(directory, "stem.ogg"), "invalid audio");
            File.WriteAllBytes(Path.Combine(directory, "stem.wav"), createWave(44100, 44100, 440));
            using var store = new BmsAudioResourceStore(directory);
            using var processor = await store.OpenPcmAsync("stem.ogg", 1, default);
            var chunks = BmsPcmTestHelpers.ProcessChunks(processor);
            Assert.That(chunks.Sum(chunk => chunk.FrameCount), Is.EqualTo(44100));
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    [TestCase(0.5)]
    [TestCase(0.75)]
    [TestCase(1.0)]
    [TestCase(1.5)]
    [TestCase(2.0)]
    public void FixedTempoChangesDurationWithoutChangingPitch(double rate)
    {
        var wave = createWave(44100, 44100 * 2, 440);
        using var processor = BmsFixedRatePcmProcessor.CreateFromMemory(wave, rate);
        var chunks = BmsPcmTestHelpers.ProcessChunks(processor);
        var asset = BmsPcmTestHelpers.CreateAsset(chunks);
        var samples = chunks.SelectMany(chunk => chunk.Samples).ToArray();
        var expectedFrames = 44100 * 2 / rate;

        Assert.Multiple(() =>
        {
            Assert.That(asset.TotalFrameCount, Is.EqualTo(expectedFrames).Within(2500));
            Assert.That(estimateFrequency(samples, 44100, 2, 4410), Is.EqualTo(440).Within(3));
        });
    }

    [TestCase(1.0)]
    [TestCase(0.75)]
    public void DecodingSurvivesOutputDeviceRecreation(double rate)
    {
        var wave = createWave(44100, 44100 * 2, 440);
        using var processor = BmsFixedRatePcmProcessor.CreateFromMemory(wave, rate);
        using var chunks = processor.ProcessChunks().GetEnumerator();
        Assert.That(chunks.MoveNext(), Is.True);
        var frames = (long)chunks.Current.FrameCount;

        // Device replacement must leave the worker's independent decode stream alive.
        Bass.Free();
        Assert.That(Bass.Init(0, 44100, DeviceInitFlags.Default, IntPtr.Zero, IntPtr.Zero), Is.True);

        while (chunks.MoveNext())
            frames += chunks.Current.FrameCount;

        Assert.That(frames, Is.EqualTo(44100 * 2 / rate).Within(2500));
    }

    [Test]
    public async Task AssetCacheDeduplicatesAndPublishesStartupBuffer()
    {
        var wave = createWave(44100, 44100, 440);
        using var cache = new BmsPcmAssetCache((_, _) => Task.FromResult(BmsFixedRatePcmProcessor.CreateFromMemory(wave, 1)));
        using var first = cache.Acquire("same.wav");
        using var second = cache.Acquire("same.wav");

        await Task.WhenAll(first.Ready, second.Ready);

        Assert.Multiple(() =>
        {
            Assert.That(second.Asset, Is.SameAs(first.Asset));
            Assert.That(first.Asset.PublishedFrameCount, Is.GreaterThanOrEqualTo(BmsFixedRatePcmProcessor.DEFAULT_CHUNK_FRAMES * 2));
            Assert.That(first.Asset.State, Is.AnyOf(BmsPcmAssetState.Ready, BmsPcmAssetState.Complete));
        });

        await BmsPcmTestHelpers.WaitForCompletionAsync(first.Asset);
        Assert.That(first.Asset.IsComplete, Is.True);

    }

    [Test]
    public async Task LateLiveKeysoundCanFinishAfterItsScheduledLeaseExpires()
    {
        var directory = Directory.CreateTempSubdirectory("bms-late-keysound");
        try
        {
            File.WriteAllBytes(Path.Combine(directory.FullName, "key.wav"), createWave(44100, 44100, 440));
            var chartTime = 6000d;
            var mixer = new BmsPcmVoiceMixer();
            using var playback = new BmsPcmPlaybackController(new Dictionary<int, BmsSampleDefinition> { [1] = new("key.wav") },
                directory.FullName, 1, [new BmsSampleUsage(1, 1000)], new BindableDouble(1), () => chartTime, mixer);
            playback.Initialise(default, chartTime);
            Assert.That(playback.PreparedSampleKeys, Is.Empty);

            playback.QueueLivePlay(1, 100);
            var asset = BmsPcmMaintenanceTest.Field<Dictionary<int, BmsPcmAssetLease>>(playback, "leases")[1].Asset;
            await BmsPcmTestHelpers.WaitForCompletionAsync(asset);
            var cache = BmsPcmMaintenanceTest.Field<BmsPcmAssetCache>(playback, "assetCache");
            // Exercise the production budget check without allocating hundreds of megabytes in a test.
            typeof(BmsPcmAssetCache).GetField("residentPcmBytes", BindingFlags.Instance | BindingFlags.NonPublic)!
                .SetValue(cache, 513L * 1024 * 1024);

            playback.Update(chartTime);
            Assert.That(playback.IsSampleReady(1), Is.True);
            playback.SubmitLivePlayBatch();
            playback.Update(chartTime);
            Assert.That(playback.PreparedSampleKeys, Is.Empty);
            Assert.That(asset.IsComplete, Is.True, "The queued play still needs the PCM.");

            var first = BmsPcmTestHelpers.RenderFrames(mixer, 256);
            Assert.That(first.Any(sample => sample != 0), Is.True);
            playback.Update(chartTime);
            Assert.That(mixer.ActiveVoiceCount, Is.EqualTo(1));
            var rest = BmsPcmTestHelpers.RenderFrames(mixer, (int)asset.TotalFrameCount - 256);
            Assert.That(rest[^512..].Any(sample => sample != 0), Is.True);
            Assert.That(mixer.ActiveVoiceCount, Is.Zero);

            playback.Update(chartTime);
            Assert.That(asset.State, Is.EqualTo(BmsPcmAssetState.Disposed));
        }
        finally
        {
            File.Delete(Path.Combine(directory.FullName, "key.wav"));
            directory.Delete();
        }
    }

    [TestCase(1.0, false)]
    [TestCase(0.75, false)]
    [TestCase(1.0, true)]
    [TestCase(0.75, true)]
    public async Task CacheCancellationReleasesConcurrentDecodeSources(double rate, bool recreateDevice)
    {
        var wave = createWave(44100, 44100 * 10, 440);
        var cache = new BmsPcmAssetCache((_, _) => Task.FromResult(BmsFixedRatePcmProcessor.CreateFromMemory(wave, rate)));
        var leases = Enumerable.Range(0, 64).Select(i => cache.Acquire($"cancellation-{i}.wav")).ToArray();
        try
        {
            await Task.WhenAll(leases.Select(lease => lease.Ready)).WaitAsync(TimeSpan.FromSeconds(20));
            Assert.That(leases.All(lease => lease.Asset.PublishedFrameCount >= BmsFixedRatePcmProcessor.DEFAULT_CHUNK_FRAMES * 2), Is.True);
            var incomplete = leases.Count(lease => !lease.Asset.IsComplete);
            TestContext.Progress.WriteLine($"Decode sources pending at cancellation: {incomplete}/64; rate {rate}; recreate {recreateDevice}");
            Assert.That(incomplete, Is.GreaterThan(0), "The fixture must cancel live decoders, not only completed assets.");
            if (recreateDevice)
            {
                Bass.Free();
                Assert.That(Bass.Init(0, 44100, DeviceInitFlags.Default, IntPtr.Zero, IntPtr.Zero), Is.True);
            }
            // Ready releases the processing slot while each decoder retains its native
            // stream. Cancellation must join those workers before clearing the assets.
            cache.Dispose();
            Assert.That(leases.All(lease => lease.Asset.State == BmsPcmAssetState.Disposed), Is.True);
        }
        finally
        {
            cache.Dispose();
            foreach (var lease in leases)
                lease.Dispose();
        }
    }

    [Test]
    public async Task ReleasedAssetBecomesEvictableWhenDecodingCompletes()
    {
        var data = new TaskCompletionSource<byte[]?>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var cache = new BmsPcmAssetCache(async (_, token) => BmsFixedRatePcmProcessor.CreateFromMemory((await data.Task.WaitAsync(token))!, 1));
        using var lease = cache.Acquire("delayed.wav");
        typeof(BmsPcmAssetCache).GetField("residentPcmBytes", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .SetValue(cache, 513L * 1024 * 1024);
        lease.Dispose();
        cache.EvictUnused();
        Assert.That(lease.Asset.State, Is.EqualTo(BmsPcmAssetState.Preparing));

        // The first eviction finds no eligible resource. Completion must request a new pass
        // even though no further leases are released and the budget was already exceeded.
        data.SetResult(createWave(44100, 1024, 440));
        await lease.Ready.WaitAsync(TimeSpan.FromSeconds(5));
        cache.EvictUnused();
        Assert.That(lease.Asset.State, Is.EqualTo(BmsPcmAssetState.Disposed));
    }

    [TestCase(0.5)]
    [TestCase(1)]
    [TestCase(2)]
    public async Task PracticeProbesDurationsBeforeDecodingAndRetainsFuturePrefetch(double rate)
    {
        var directory = Directory.CreateTempSubdirectory("bms-practice-audio").FullName;
        var chartTime = 1000d;
        try
        {
            File.WriteAllBytes(Path.Combine(directory, "long.wav"), createWave(44100, 88200, 440));
            File.WriteAllBytes(Path.Combine(directory, "short.wav"), createWave(44100, 22050, 440));
            BmsSampleUsage[] usages =
            [
                new(1, 0, ResumeAfterSeek: true), new(1, 200, ResumeAfterSeek: true),
                new(2, 0, ResumeAfterSeek: true), new(3, 1000, ResumeAfterSeek: true),
                new(4, 2000, ResumeAfterSeek: true), new(5, 0, ResumeAfterSeek: true), new(5, 25000, ResumeAfterSeek: true),
            ];
            var definitions = new Dictionary<int, BmsSampleDefinition>
            {
                [1] = new("long.wav"), [2] = new("short.wav"), [3] = new("long.wav"), [4] = new("long.wav"), [5] = new("short.wav"),
            };
            using var store = new BmsAudioResourceStore(directory);
            var resolved = definitions.ToDictionary(pair => pair.Key, pair => store.ResolveSamplePath(pair.Value.Path)!);
            var plan = new BmsPracticeAudioPreparation(usages);
            var resources = plan.GetDurationResources(chartTime, resolved);
            Assert.That(resources.Keys, Is.EquivalentTo((ushort[])[1, 2, 3, 5]));
            var calls = 0;
            var cache = new BmsSampleDurationCache(path =>
            {
                System.Threading.Interlocked.Increment(ref calls);
                return BmsSampleDurationCache.Probe(path);
            });
            var durations = await cache.GetAsync(resources.Values, default);
            await cache.GetAsync(resources.Values, default);
            Assert.That(calls, Is.EqualTo(2), "Sample aliases and repeated attempts share one query per resource.");
            plan.SetDurations(resources.ToDictionary(pair => pair.Key, pair => durations[pair.Value]));
            using var controller = new BmsPcmPlaybackController(definitions, directory, rate, plan.GetPlaybackUsages(usages, chartTime),
                new BindableDouble(1), () => chartTime, new BmsPcmVoiceMixer());
            controller.Initialise(default, chartTime, knownLengths: plan.KnownLengths);
            await controller.WaitForPreparedSamplesAsync(default, plan.GetResumeOffsets(chartTime));
            Assert.That(controller.PreparedSampleKeys, Is.EquivalentTo((ushort[])[1, 3, 4]));
            Assert.That(controller.IsSampleReady(1, 800), Is.True);
            Assert.That(controller.GetSampleLength(1), Is.EqualTo(2000).Within(1));
            Assert.That(controller.GetSampleLength(2), Is.EqualTo(500).Within(1));
            chartTime = 15000;
            controller.Update(chartTime);
            Assert.That(controller.PreparedSampleKeys, Does.Contain((ushort)5), "Skipping an expired trigger must not skip a later prefetch for the same key.");
        }
        finally
        {
            foreach (var path in Directory.EnumerateFiles(directory))
                File.Delete(path);
            Directory.Delete(directory);
        }
    }

    private static byte[] createWave(int sampleRate, int frames, double frequency)
    {
        const short channels = 1;
        const short bits_per_sample = 16;
        var dataBytes = frames * channels * bits_per_sample / 8;
        using var stream = new MemoryStream(44 + dataBytes);
        using var writer = new BinaryWriter(stream);

        writer.Write("RIFF"u8);
        writer.Write(36 + dataBytes);
        writer.Write("WAVE"u8);
        writer.Write("fmt "u8);
        writer.Write(16);
        writer.Write((short)1);
        writer.Write(channels);
        writer.Write(sampleRate);
        writer.Write(sampleRate * channels * bits_per_sample / 8);
        writer.Write((short)(channels * bits_per_sample / 8));
        writer.Write(bits_per_sample);
        writer.Write("data"u8);
        writer.Write(dataBytes);

        for (var frame = 0; frame < frames; frame++)
            writer.Write((short)(Math.Sin(2 * Math.PI * frequency * frame / sampleRate) * short.MaxValue * 0.5));

        writer.Flush();
        return stream.ToArray();
    }

    private static double estimateFrequency(float[] samples, int sampleRate, int channels, int skipFrames)
    {
        var frames = samples.Length / channels;
        var crossings = 0;

        for (var frame = Math.Max(1, skipFrames + 1); frame < frames - skipFrames; frame++)
        {
            if (samples[(frame - 1) * channels] <= 0 && samples[frame * channels] > 0)
                crossings++;
        }

        return crossings * sampleRate / (double)Math.Max(1, frames - skipFrames * 2);
    }
}
