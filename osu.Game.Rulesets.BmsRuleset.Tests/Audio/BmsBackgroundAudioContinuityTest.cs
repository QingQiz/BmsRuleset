using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using NUnit.Framework;
using osu.Framework.Audio;
using osu.Framework.Bindables;
using osu.Framework.Timing;
using osu.Game.Rulesets.BmsRuleset.BmsParser;
using osu.Game.Rulesets.BmsRuleset.Media.Audio.Mixing.Pcm;
using osu.Game.Rulesets.BmsRuleset.Media.Audio.Playback;
using osu.Game.Rulesets.BmsRuleset.Media.Audio.Samples;
using osu.Game.Rulesets.UI;

namespace osu.Game.Rulesets.BmsRuleset.Tests.Audio;

[TestFixture]
public class BmsBackgroundAudioContinuityTest
{
    private const BindingFlags private_instance = BindingFlags.Instance | BindingFlags.NonPublic;
    private readonly ManualClock source = new();
    private TestClock clock = null!;
    private BmsPcmPlaybackController controller = null!;
    private BmsPcmVoiceMixer mixer = null!;
    private BmsSamplePlayback playback = null!;
    private BmsBackgroundAudioPlayer background = null!;
    private readonly BindableBool disabled = new();
    private readonly BindableBool paused = new();

    [SetUp]
    public void SetUp()
    {
        source.CurrentTime = 0;
        source.IsRunning = true;
        disabled.Value = paused.Value = false;
        clock = new TestClock(source);
        mixer = new BmsPcmVoiceMixer();
        playback = new BmsSamplePlayback(new Dictionary<int, BmsSampleDefinition>());
        controller = new BmsPcmPlaybackController(Enumerable.Range(0, 2).ToDictionary(key => key, key => new BmsSampleDefinition($"sample-{key}")), null, 1, null,
            playback.MasterVolume.Result, () => source.CurrentTime, mixer);
        var leases = BmsPcmMaintenanceTest.Field<Dictionary<int, BmsPcmAssetLease>>(controller, "leases");
        var resources = BmsPcmMaintenanceTest.Field<Dictionary<int, string>>(controller, "resolvedResources");
        for (int key = 0; key < 2; key++)
        {
            resources[key] = $"sample-{key}";
            var asset = BmsPcmTestHelpers.CreateAsset([new BmsPcmChunk(0, 88200, Enumerable.Repeat(0.1f, 176400).ToArray())]);
            leases[key] = new BmsPcmAssetLease(asset, Task.CompletedTask, () => { });
        }

        // Drive the real controller and mixer synchronously so assertions measure PCM, not audio-thread timing.
        var session = new BmsPcmPlaybackSession(new Dictionary<int, BmsSampleDefinition>(), null, 1, null, null!, () => source.CurrentTime, playback.MasterVolume.Result);
        typeof(BmsPcmPlaybackSession).GetProperty(nameof(BmsPcmPlaybackSession.Controller), private_instance)!.SetValue(session, controller);
        typeof(BmsSamplePlayback).GetField("PlaybackSession", private_instance)!.SetValue(playback, session);
    }

    [TearDown]
    public void TearDown()
    {
        background?.Dispose();
        playback.Dispose();
        paused.UnbindAll();
        disabled.UnbindAll();
    }

    [Test]
    public void GameplayGainFadesAndRestoresActiveBackgroundAndKeysound()
    {
        var gain = new BindableDouble(1);
        playback.MasterVolume.AddSource(gain);
        createBackground([new BmsSampleEvent(0, 1, 100)]);
        advanceTo(0);
        controller.QueueLivePlay(0, 100);
        controller.SubmitLivePlayBatch();
        foreach (var volume in new[] { 1, 0.5, 0, 1 })
        {
            gain.Value = volume;
            controller.Update(source.CurrentTime);
            Assert.That(BmsPcmTestHelpers.RenderFrames(mixer, 441)[^1], Is.EqualTo(0.2 * volume).Within(1e-6));
            Assert.That(mixer.ActiveVoiceCount, Is.EqualTo(2));
        }
    }

    [TestCase(20)]
    [TestCase(300)]
    public void ForwardCatchUpKeepsKeysoundTailAfterRecovery(double elapsed)
    {
        createBackground([]);
        advanceTo(0);
        controller.Play(0, 100, 0);
        assertSounding();

        clock.CatchingUp.Value = disabled.Value = true;
        advanceTo(10);
        assertSounding();
        clock.CatchingUp.Value = disabled.Value = false;
        advanceTo(10 + elapsed);
        assertSounding();
    }

    [Test]
    public void ForwardCatchUpStillPlaysTheLatestLiveKeysound()
    {
        createBackground([]);
        advanceTo(0);
        clock.CatchingUp.Value = disabled.Value = true;
        advanceTo(10);
        for (var i = 0; i < 1000; i++)
            controller.QueueLivePlay(0, 100);
        controller.SubmitLivePlayBatch();
        assertSounding();
        Assert.That(mixer.ActiveVoiceCount, Is.EqualTo(1), "A slow frame should emit the latest trigger, without replaying the entire burst.");
    }

    [Test]
    public void SameFrameStopDoesNotStartTheReleasedHeadOrDiscardItsReplacement()
    {
        controller.QueueLivePlay(0, 100, owner: 1);
        controller.ControlLiveVoice(1, stop: true, muted: false);
        controller.SubmitLivePlayBatch();
        Assert.That(BmsPcmTestHelpers.RenderFrames(mixer, 150), Is.All.Zero);

        controller.QueueLivePlay(0, 100, owner: 1);
        controller.ControlLiveVoice(1, stop: true, muted: false);
        controller.QueueLivePlay(0, 100, owner: 2);
        controller.SubmitLivePlayBatch();
        Assert.That(BmsPcmTestHelpers.RenderFrames(mixer, 150)[^1], Is.EqualTo(.1f).Within(1e-6));
    }

    [Test]
    public void LateBackgroundEventDoesNotCutAnUnrelatedKeysound()
    {
        createBackground([new BmsSampleEvent(100, 1, 100)]);
        advanceTo(0);
        controller.Play(0, 100, 0);
        assertSounding();
        advanceTo(250);
        BmsPcmTestHelpers.RenderFrames(mixer, 441);
        Assert.That(mixer.ActiveVoiceCount, Is.EqualTo(2), "Recover the late BGM without discarding the key's tail.");
    }

    [Test]
    public void CatchUpResumesBackgroundEventsThatOccurredWhileBlocked()
    {
        createBackground([new BmsSampleEvent(100, 1, 100)]);
        advanceTo(0);
        clock.CatchingUp.Value = disabled.Value = true;
        advanceTo(200);
        clock.CatchingUp.Value = disabled.Value = false;
        advanceTo(250);
        assertSounding();
    }

    [Test]
    public void RewindStillDiscardsTheOldKeysound()
    {
        createBackground([]);
        advanceTo(1000);
        controller.Play(0, 100, 0);
        assertSounding();
        clock.IsRewinding = true;
        advanceTo(500);
        var output = BmsPcmTestHelpers.RenderFrames(mixer, 441);
        Assert.That(output[^1], Is.Zero);
    }

    [Test]
    public void ExplicitPauseStillSilencesAudioDuringCatchUp()
    {
        createBackground([]);
        advanceTo(0);
        controller.Play(0, 100, 0);
        assertSounding();
        clock.CatchingUp.Value = disabled.Value = true;
        advanceTo(10);
        paused.Value = true;
        advanceTo(10);
        Assert.That(BmsPcmTestHelpers.RenderFrames(mixer, 441), Is.All.Zero);
    }

    [Test]
    public void PauseDuringCatchUpStillResetsVoicesOnResume()
    {
        createBackground([]);
        advanceTo(0);
        controller.Play(0, 100, 0);
        assertSounding();
        clock.CatchingUp.Value = disabled.Value = true;
        advanceTo(10);
        paused.Value = true;
        advanceTo(10);
        paused.Value = false;
        advanceTo(20);
        clock.CatchingUp.Value = disabled.Value = false;
        advanceTo(500);
        Assert.That(BmsPcmTestHelpers.RenderFrames(mixer, 441)[^1], Is.Zero);
    }

    [Test]
    public void ForwardRecoveryDoesNotRestartConsumedBackground()
    {
        var leases = BmsPcmMaintenanceTest.Field<Dictionary<int, BmsPcmAssetLease>>(controller, "leases");
        leases[1].Dispose();
        var samples = Enumerable.Range(0, 88200).SelectMany(i => new[] { i / 88200f, i / 88200f }).ToArray();
        leases[1] = new BmsPcmAssetLease(BmsPcmTestHelpers.CreateAsset([new BmsPcmChunk(0, 88200, samples)]), Task.CompletedTask, () => { });
        createBackground([new BmsSampleEvent(0, 1, 100)]);
        advanceTo(0);
        BmsPcmTestHelpers.RenderFrames(mixer, 4410);
        clock.CatchingUp.Value = disabled.Value = true;
        advanceTo(200);
        clock.CatchingUp.Value = disabled.Value = false;
        advanceTo(500);
        var output = BmsPcmTestHelpers.RenderFrames(mixer, 441);
        Assert.That(output[^1], Is.EqualTo(4850 / 88200f).Within(0.00001), "A consumed BGM keeps its actual audio cursor.");
    }

    [Test]
    public void StoppedForwardSeekStillDiscardsKeysounds()
    {
        createBackground([]);
        advanceTo(0);
        controller.Play(0, 100, 0);
        assertSounding();
        source.IsRunning = false;
        advanceTo(500);
        Assert.That(BmsPcmTestHelpers.RenderFrames(mixer, 441)[^1], Is.Zero);
    }

    [TestCase(1000, 2000, 1900)]
    [TestCase(2000, 1000, 1100)]
    public void ExplicitRunningSeekSuppressesHistoricalKeysUntilTarget(double start, double target, double intermediate)
    {
        createBackground([]);
        advanceTo(start);
        controller.Play(0, 100, 0);
        assertSounding();
        background.NotifySeek(target);
        clock.IsRewinding = target < start;
        clock.CatchingUp.Value = disabled.Value = true;
        advanceTo(intermediate);
        controller.QueueLivePlay(0, 100);
        controller.SubmitLivePlayBatch();
        Assert.That(BmsPcmTestHelpers.RenderFrames(mixer, 441), Is.All.Zero);

        clock.IsRewinding = false;
        clock.CatchingUp.Value = disabled.Value = false;
        advanceTo(target);
        controller.QueueLivePlay(1, 100);
        controller.SubmitLivePlayBatch();
        assertSounding();
        Assert.That(mixer.ActiveVoiceCount, Is.EqualTo(1), "Only the new target's key should play.");
    }

    [Test]
    public void RunningRewindResumesAudioWhenSourceAdvancesPastOriginalTarget()
    {
        createBackground([new BmsSampleEvent(0, 1, 100)]);
        advanceTo(1500);
        assertSounding();
        background.NotifySeek(500);
        clock.IsRewinding = true;
        clock.CatchingUp.Value = disabled.Value = true;
        advanceTo(550);
        Assert.That(BmsPcmTestHelpers.RenderFrames(mixer, 441), Is.All.Zero);

        clock.IsRewinding = false;
        clock.CatchingUp.Value = disabled.Value = false;
        advanceTo(560);
        assertSounding();
        controller.QueueLivePlay(0, 100);
        controller.SubmitLivePlayBatch();
        assertSounding();
        Assert.That(mixer.ActiveVoiceCount, Is.EqualTo(2), "Background and new replay keys resume without another seek.");
    }

    private void createBackground(BmsSampleEvent[] events)
    {
        background = new BmsBackgroundAudioPlayer(events, paused) { Clock = clock };
        typeof(BmsBackgroundAudioPlayer).GetProperty("samplePlayback", private_instance)!.SetValue(background, playback);
        typeof(BmsBackgroundAudioPlayer).GetProperty("gameplayClock", private_instance)!.SetValue(background, clock);
        BmsPcmMaintenanceTest.Field<BindableBool>(background, "sourceIsPaused").BindTo(paused);
        BmsPcmMaintenanceTest.Field<IBindable<bool>>(background, "samplePlaybackDisabled").BindTo(disabled);
    }

    private void advanceTo(double time)
    {
        source.CurrentTime = time;
        clock.ProcessFrame();
        typeof(BmsBackgroundAudioPlayer).GetMethod("Update", private_instance)!.Invoke(background, null);
        controller.SubmitLivePlayBatch();
    }

    private void assertSounding()
    {
        var output = BmsPcmTestHelpers.RenderFrames(mixer, 441);
        Assert.That(output[^1], Is.GreaterThan(0.05), "Sound must survive after the 5 ms epoch-replacement fade.");
    }

    private sealed class TestClock(ManualClock sourceClock) : FramedClock(sourceClock), IFrameStableClock
    {
        public BindableBool CatchingUp { get; } = new();
        public IBindable<bool> IsCatchingUp => CatchingUp;
        public IBindable<bool> WaitingOnFrames { get; } = new BindableBool();
        public double StartTime => 0;
        public double GameplayStartTime => 0;
        public IAdjustableAudioComponent AdjustmentsFromMods { get; } = new AudioAdjustments();
        public IBindable<bool> IsPaused { get; } = new BindableBool();
        public bool IsRewinding { get; set; }
    }
}
