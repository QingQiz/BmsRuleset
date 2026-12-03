using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using NUnit.Framework;
using osu.Framework.Bindables;
using osu.Game.Rulesets.BmsRuleset.Media.Audio.Mixing.Pcm;
using osu.Game.Rulesets.BmsRuleset.Media.Audio.Samples;

namespace osu.Game.Rulesets.BmsRuleset.Tests.Audio;

[TestFixture]
public class BmsPcmMaintenanceTest
{
    [Test]
    public void UnchangedSampleLifetimesDoNotAllocate()
    {
        using var controller = CreateController(1000);
        // Warm tiered JIT and lazy length storage before checking steady-state allocations.
        for (var i = 0; i < 256; i++)
            controller.Update(0);
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 100; i++)
            controller.Update(0);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.That(allocated, Is.Zero);
        Assert.That(controller.PreparedSampleKeys.Count(), Is.EqualTo(1000));
    }

    [Test]
    public void UnchangedOverBudgetCacheDoesNotAllocate()
    {
        var (cache, leases) = CreatePinnedCache(1000);
        using (cache)
        {
            cache.EvictUnused();
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < 100; i++)
                cache.EvictUnused();
            var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

            Assert.That(allocated, Is.Zero);
            Assert.That(leases.All(lease => lease.Asset.IsComplete), Is.True);
        }
    }

    [Test]
    public void ExpiredSamplesAreReleasedOnceAndLengthsRemainAvailable()
    {
        using var controller = CreateController(3);
        var ends = Field<Dictionary<int, double>>(controller, "lifetimeEnds");
        ends[0] = 10;
        ends[1] = 20;
        ends[2] = 30;
        controller.Update(20 + 1000d / 44100);
        Assert.That(controller.PreparedSampleKeys, Is.EquivalentTo((ushort[])[1, 2]));
        controller.Update(31);
        controller.Update(32);
        Assert.That(controller.PreparedSampleKeys, Is.Empty);
        Assert.That(controller.GetSampleLength(0), Is.GreaterThan(0));
    }

    [Test]
    public void CacheEvictsReleasedAssetsButPreservesReacquiredAssets()
    {
        var (cache, leases) = CreatePinnedCache(2);
        using (cache)
        {
            cache.EvictUnused();
            leases[0].Dispose();
            using var additional = cache.Acquire("0");
            cache.EvictUnused();
            Assert.That(additional.Asset.IsComplete, Is.True);
            additional.Dispose();
            cache.EvictUnused();
            Assert.That(additional.Asset.State, Is.EqualTo(BmsPcmAssetState.Disposed));
            Assert.That(leases[1].Asset.IsComplete, Is.True);
        }
    }

    [Test]
    public void MultiplePendingPlaysCanBecomeReadyInOneUpdate()
    {
        using var controller = CreateController(2);
        var resources = Field<Dictionary<int, string>>(controller, "resolvedResources");
        var leases = Field<Dictionary<int, BmsPcmAssetLease>>(controller, "leases");
        for (int key = 0; key < 2; key++)
        {
            resources[key] = key.ToString(System.Globalization.CultureInfo.InvariantCulture);
            leases[key].Dispose();
            leases[key] = new BmsPcmAssetLease(new BmsPcmAsset(44100, 2), Task.CompletedTask, () => { });
            controller.Play(key, 100, 0);
        }

        foreach (var lease in leases.Values)
        {
            lease.Asset.Publish(new BmsPcmChunk(0, 1, [0.1f, 0.1f]));
            lease.Asset.Complete(1);
        }

        controller.Update(0);
        Assert.That(Field<IDictionary>(controller, "pendingPlays"), Is.Empty);
        var output = new float[2];
        Field<BmsPcmVoiceMixer>(controller, "mixer").Render(output);
        Assert.That(output[0], Is.GreaterThan(0));
    }

    internal static BmsPcmPlaybackController CreateController(int count)
    {
        var controller = new BmsPcmPlaybackController(Enumerable.Range(0, count).ToDictionary(key => key, _ => new BmsSampleDefinition("sample")), null, 1, null,
            new BindableDouble(1), () => 0, new BmsPcmVoiceMixer());
        var leases = Field<Dictionary<int, BmsPcmAssetLease>>(controller, "leases");
        for (var i = 0; i < count; i++)
            leases.Add(i, new BmsPcmAssetLease(CreateAsset(), Task.CompletedTask, () => { }));
        return controller;
    }

    [Test]
    public void LiveBatchCoalescesRetriggersBeforeAllocatingMixerCommands()
    {
        using var controller = CreateController(1);
        Field<Dictionary<int, string>>(controller, "resolvedResources")[0] = "sample";
        var mixer = Field<BmsPcmVoiceMixer>(controller, "mixer");
        var output = new float[2];
        controller.QueueLivePlay(0, 100);
        controller.SubmitLivePlayBatch();
        mixer.Render(output);
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 1000; i++)
            controller.QueueLivePlay(0, i == 999 ? 0 : 100);
        controller.SubmitLivePlayBatch();
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        mixer.Render(output);
        Assert.That(output[0], Is.Zero, "The final retrigger's volume wins at the shared output frame.");
        Assert.That(allocated, Is.LessThan(32_000));
    }

    [Test]
    public void ConsecutiveLiveBatchesKeepCommandsIndependentUntilTheMixerConsumesThem()
    {
        using var controller = CreateController(10);
        var resources = Field<Dictionary<int, string>>(controller, "resolvedResources");
        var leases = Field<Dictionary<int, BmsPcmAssetLease>>(controller, "leases");
        var mixer = Field<BmsPcmVoiceMixer>(controller, "mixer");
        var reference = new BmsPcmVoiceMixer();
        var firstBatch = new BmsVoicePlay[8];
        for (int key = 0; key < 10; key++)
            resources[key] = key.ToString(System.Globalization.CultureInfo.InvariantCulture);
        for (int key = 0; key < firstBatch.Length; key++)
        {
            controller.QueueLivePlay(key, 10 + key);
            firstBatch[key] = new BmsVoicePlay(leases[key].Asset, key, 0, (10 + key) / 100f);
        }
        controller.SubmitLivePlayBatch();
        reference.SubmitPlayBatch(firstBatch);

        controller.QueueLivePlay(8, 40);
        controller.SubmitLivePlayBatch();
        reference.SubmitPlayBatch([new BmsVoicePlay(leases[8].Asset, 8, 0, 0.4f)]);
        controller.QueuePlay(9, 100, 1000);
        controller.SubmitLivePlayBatch();
        controller.SubmitLivePlayBatch();

        var actual = BmsPcmTestHelpers.RenderFrames(mixer, 4);
        var expected = BmsPcmTestHelpers.RenderFrames(reference, 4);
        Assert.That(expected[0], Is.GreaterThan(0));
        Assert.That(actual, Is.EqualTo(expected), "Smaller, expired and empty batches must not overwrite queued PCM commands or replay stale entries.");
        Assert.That(mixer.ActiveVoiceCount, Is.Zero);
    }

    [Test]
    public void CatchUpSustainsExistingAudioButPauseAndSeekStillStopIt()
    {
        using var controller = CreateController(1);
        Field<Dictionary<int, string>>(controller, "resolvedResources")[0] = "sample";
        var leases = Field<Dictionary<int, BmsPcmAssetLease>>(controller, "leases");
        leases[0].Dispose();
        leases[0] = new BmsPcmAssetLease(BmsPcmTestHelpers.CreateAsset([new BmsPcmChunk(0, 8, Enumerable.Repeat(0.1f, 16).ToArray())]), Task.CompletedTask, () => { });
        var mixer = Field<BmsPcmVoiceMixer>(controller, "mixer");
        var output = new float[2];
        controller.Play(0, 100, 0);
        mixer.Render(output);
        Assert.That(output[0], Is.GreaterThan(0));

        controller.SetPlaybackBlocked(true, keepExistingVoices: true);
        controller.QueueLivePlay(0, 100);
        controller.SubmitLivePlayBatch();
        Assert.That(Field<IList>(controller, "livePlays"), Is.Empty);
        mixer.Render(output);
        Assert.That(output[0], Is.GreaterThan(0), "Catch-up suppresses stale triggers without cutting existing audio.");

        controller.SetPlaybackBlocked(true);
        mixer.Render(output);
        Assert.That(output[0], Is.Zero, "A user pause during catch-up still pauses the mixer.");
        controller.SetPlaybackBlocked(true, keepExistingVoices: true);
        mixer.Render(output);
        Assert.That(output[0], Is.GreaterThan(0));
        controller.StopAll();
        BmsPcmTestHelpers.RenderFrames(mixer, 256);
        mixer.Render(output);
        Assert.That(output[0], Is.Zero, "A seek still replaces all old voices.");
    }

    [Test]
    public void DeferredLivePlaySurvivesPreparationCompletingDuringPause()
    {
        using var controller = CreateController(1);
        Field<Dictionary<int, string>>(controller, "resolvedResources")[0] = "sample";
        var leases = Field<Dictionary<int, BmsPcmAssetLease>>(controller, "leases");
        leases[0].Dispose();
        var asset = new BmsPcmAsset(44100, 2);
        leases[0] = new BmsPcmAssetLease(asset, Task.CompletedTask, () => { });
        controller.QueueLivePlay(0, 100);
        controller.SubmitLivePlayBatch();
        controller.SetPlaybackBlocked(true);
        asset.Publish(new BmsPcmChunk(0, 1, [0.1f, 0.1f]));
        asset.Complete(1);
        controller.Update(0);
        var mixer = Field<BmsPcmVoiceMixer>(controller, "mixer");
        var output = new float[2];
        mixer.Render(output);
        Assert.That(output[0], Is.Zero);
        controller.SetPlaybackBlocked(false);
        controller.Update(0);
        mixer.Render(output);
        Assert.That(output[0], Is.GreaterThan(0));
    }

    [Test]
    public void LiveChordWaitsForPreparingAssetsInsteadOfLosingThem()
    {
        using var controller = CreateController(2);
        var resources = Field<Dictionary<int, string>>(controller, "resolvedResources");
        var leases = Field<Dictionary<int, BmsPcmAssetLease>>(controller, "leases");
        for (int key = 0; key < 2; key++)
        {
            resources[key] = key.ToString(System.Globalization.CultureInfo.InvariantCulture);
            leases[key].Dispose();
            leases[key] = new BmsPcmAssetLease(new BmsPcmAsset(44100, 2), Task.CompletedTask, () => { });
            controller.QueueLivePlay(key, 100);
        }

        controller.SubmitLivePlayBatch();
        foreach (var lease in leases.Values)
        {
            lease.Asset.Publish(new BmsPcmChunk(0, 1, [0.1f, 0.1f]));
            lease.Asset.Complete(1);
        }

        controller.Update(0);
        controller.SubmitLivePlayBatch();
        var output = new float[2];
        Field<BmsPcmVoiceMixer>(controller, "mixer").Render(output);
        Assert.That(output[0], Is.GreaterThan(0), "Decoder contention must not permanently discard a live chord.");
    }

    internal static (BmsPcmAssetCache Cache, BmsPcmAssetLease[] Leases) CreatePinnedCache(int count)
    {
        var cache = new BmsPcmAssetCache((_, _) => throw new InvalidOperationException("Unexpected resource load"));
        var entries = Field<IDictionary>(cache, "entries");
        var entryType = entries.GetType().GenericTypeArguments[1];
        var onUnused = Field<Action>(cache, "onAssetUnused");
        var leases = new BmsPcmAssetLease[count];
        for (var i = 0; i < count; i++)
        {
            var key = i.ToString(System.Globalization.CultureInfo.InvariantCulture);
            var asset = new BmsPcmAsset(44100, 2, onUnused);
            asset.Publish(new BmsPcmChunk(0, 1, [0.1f, 0.1f]));
            asset.Complete(1);
            entries.Add(key, Activator.CreateInstance(entryType, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                null, [asset], null));
            leases[i] = cache.Acquire(key);
        }

        // Exercise the real eviction threshold without making the test reserve half a gigabyte.
        typeof(BmsPcmAssetCache).GetField("residentPcmBytes", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(cache, 513L * 1024 * 1024);
        return (cache, leases);
    }

    internal static T Field<T>(object instance, string name) =>
        (T)instance.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(instance)!;

    internal static BmsPcmAsset CreateAsset() => BmsPcmTestHelpers.CreateAsset([new BmsPcmChunk(0, 1, [0.1f, 0.1f])]);
}
