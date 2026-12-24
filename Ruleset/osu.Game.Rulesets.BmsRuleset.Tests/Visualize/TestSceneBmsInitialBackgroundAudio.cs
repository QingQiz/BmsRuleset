#nullable enable

using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using osu.Framework.Audio;
using osu.Framework.Bindables;
using osu.Framework.Testing;
using osu.Game.Audio;
using osu.Game.Beatmaps;
using osu.Game.Configuration;
using osu.Game.IO;
using osu.Game.Rulesets.BmsRuleset.Beatmaps;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Replays;
using osu.Game.Rulesets.BmsRuleset.Media.Audio.Samples;
using osu.Game.Rulesets.BmsRuleset.Tests.Audio;
using osu.Game.Rulesets.BmsRuleset.Tests.Normal;
using osu.Game.Rulesets.BmsRuleset.UI.Gameplay;
using osu.Game.Screens.Play;
using osu.Game.Storyboards;
using osu.Game.Tests.Visual;
using osuTK.Input;

namespace osu.Game.Rulesets.BmsRuleset.Tests.Visualize;

[HeadlessTest]
public partial class TestSceneBmsInitialBackgroundAudio : BmsPlayerTestScene
{
    private int backgroundKey;
    private bool replayPlayback;

    [SetUp]
    public void ResetReplayPlayback() => replayPlayback = false;

    protected override TestPlayer CreatePlayer(Ruleset ruleset)
        => CreateBmsPlayer(replayPlayback ? beatmap => new BmsAutoGenerator(beatmap).Generate().Frames : null);

    protected override WorkingBeatmap CreateWorkingBeatmap(IBeatmap beatmap, Storyboard storyboard = null!)
    {
        var working = new BmsWorkingBeatmap(base.CreateWorkingBeatmap(beatmap, storyboard), Audio);
        working.LoadTrack().Start();
        return working;
    }

    protected override IBeatmap CreateBeatmap(RulesetInfo ruleset)
    {
        var directory = Path.Combine(BmsEmbeddedSongDecoderTest.TestSongsRoot, "Destr0yer (by 削除 feat. Nikki Simmons)");
        var path = Path.Combine(directory, "destr0yer_starhyper.bms");

        using var stream = new MemoryStream(File.ReadAllBytes(path));
        using var reader = new LineBufferedReader(stream);
        var decoded = new BmsBeatmapDecoder().Decode(reader);
        var beatmap = (BmsBeatmap)new BmsBeatmapConverter(decoded, new BmsRuleset()).Convert();

        BmsTestBeatmaps.SetupBeatmapInfo(beatmap, ruleset, endPadding: 3000, bpm: 120);
        beatmap.BeatmapInfo.Metadata.Source = directory;
        backgroundKey = beatmap.SampleDefinitions.Single(pair => pair.Value.Path.Equals("bgm1.wav", StringComparison.OrdinalIgnoreCase)).Key;
        return beatmap;
    }

    [TestCase(false)]
    [TestCase(true)]
    public void TestCancelQuickActionRestoresPlaybackGain(bool exit)
    {
        var effects = 0d;
        var hitsounds = 0d;
        var holdDelay = 0d;
        var initial = 0d;
        var focus = new BindableDouble(0.35);

        double progress() => exit ? Player.ChildrenOfType<HotkeyExitOverlay>().Single().Progress.Value
                                  : Player.ChildrenOfType<HotkeyRetryOverlay>().Single().Progress.Value;

        double gain() => BmsAudioTestAccess.GetPlaybackOutputGain(getSamplePlayback());

        AddStep("load player with muted hitsounds", () =>
        {
            hitsounds = LocalConfig.Get<double>(OsuSetting.HitsoundVolume);
            holdDelay = LocalConfig.Get<double>(OsuSetting.UIHoldActivationDelay);
            LocalConfig.SetValue(OsuSetting.HitsoundVolume, 0d);
            LocalConfig.SetValue(OsuSetting.UIHoldActivationDelay, 500d);
            initial = Audio.AggregateVolume.Value;
            Audio.AddAdjustment(AdjustableProperty.Volume, focus);
            LoadPlayer();
        });
        AddUntilStep("background is sounding", () => Player.IsLoaded && Player.Alpha == 1 && BmsAudioTestAccess.GetActiveVoiceCount(getSamplePlayback()) > 0);
        AddStep("mute effects", () =>
        {
            effects = Audio.VolumeSample.Value;
            Audio.VolumeSample.Value = 0;
        });
        AddUntilStep("PCM follows inactive volume alone", () => initial > 0 && Math.Abs(gain() - initial * focus.Value) < 1e-6);
        AddStep("hold quick action", () =>
        {
            if (exit)
                InputManager.PressKey(Key.ControlLeft);
            InputManager.PressKey(Key.Tilde);
        });
        AddUntilStep("hold fades inactive PCM", () => progress() is > 0.15 and < 1 && gain() > 0 && gain() < initial * focus.Value);
        AddStep("regain focus and cancel hold", () =>
        {
            focus.Value = 1;
            InputManager.ReleaseKey(Key.Tilde);
            if (exit)
                InputManager.ReleaseKey(Key.ControlLeft);
        });
        // The overlay updates after gameplay. Compare the submitted gain while cancellation
        // holds the progress steady, before its return animation begins.
        AddUntilStep("PCM follows hold progress", () => progress() is > 0 and < 1 && Math.Abs(gain() - initial * (1 - progress())) < 1e-6);
        AddUntilStep("PCM fully restored", () => progress() == 0 && Math.Abs(gain() - initial) < 1e-6);
        AddStep("restore audio and hotkey settings", () =>
        {
            Audio.RemoveAdjustment(AdjustableProperty.Volume, focus);
            Audio.VolumeSample.Value = effects;
            LocalConfig.SetValue(OsuSetting.HitsoundVolume, hitsounds);
            LocalConfig.SetValue(OsuSetting.UIHoldActivationDelay, holdDelay);
        });
    }

    [Test]
    public void TestLongBackgroundTrackStartsDuringLeadIn()
    {
        AddStep("load player", LoadPlayer);
        AddUntilStep("drawable ruleset created", () => Player.DrawableRuleset != null);
        AddUntilStep("player loaded", () => Player.IsLoaded && Player.LoadedBeatmapSuccessfully);
        AddUntilStep("sample playback loaded", () => getSamplePlayback().IsLoaded);
        AddUntilStep("initial background sample loaded", () => getSamplePlayback().IsSampleReady(backgroundKey));
        AddAssert("still before first note", () => Player.GameplayClockContainer.CurrentTime < Player.GameplayState.Beatmap.HitObjects[0].StartTime);
        AddAssert("sample playback enabled", () => !((ISamplePlaybackDisabler)Player).SamplePlaybackDisabled.Value);
        AddAssert("frame clock not catching up", () => !Player.DrawableRuleset.FrameStableClock.IsCatchingUp.Value);
        AddUntilStep("past first background event", () => Player.GameplayClockContainer.CurrentTime >= 1000);
        AddUntilStep("background starts or first note reached", () =>
            BmsAudioTestAccess.GetActiveVoiceCount(getSamplePlayback()) > 0
            || Player.GameplayClockContainer.CurrentTime >= Player.GameplayState.Beatmap.HitObjects[0].StartTime);
        AddAssert("long background sample started before first note", () =>
            BmsAudioTestAccess.GetActiveVoiceCount(getSamplePlayback()) > 0
            && Player.GameplayClockContainer.CurrentTime < Player.GameplayState.Beatmap.HitObjects[0].StartTime);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void TestRunningSeekBlocksAudioUntilSimulationReachesTarget(bool withReplay)
    {
        Func<bool> isBlocked = null!;
        var target = 0d;
        AddStep("load player", () => { replayPlayback = withReplay; LoadPlayer(); });
        AddUntilStep("player and PCM ready", () => Player.IsLoaded && Player.LoadedBeatmapSuccessfully
                                                  && getSamplePlayback().IsSampleReady(backgroundKey));
        AddUntilStep("background is sounding", () => BmsAudioTestAccess.GetActiveVoiceCount(getSamplePlayback()) > 0);
        AddStep("seek while playing", () =>
        {
            isBlocked = BmsAudioTestAccess.CreatePlaybackBlockedReader(getSamplePlayback());
            target = Player.GameplayClockContainer.CurrentTime + 500;
            Player.Seek(target);
            Assert.That(isBlocked(), Is.True, "The real source-clock seek event must suppress historical replay samples immediately.");
        });
        AddUntilStep("simulation reaches seek target", () => Player.DrawableRuleset.FrameStableClock.CurrentTime >= target && !isBlocked());
        AddUntilStep("background resumes at target", () => BmsAudioTestAccess.GetActiveVoiceCount(getSamplePlayback()) > 0);
    }

    private BmsSamplePlayback getSamplePlayback() =>
        ((BmsDrawableRuleset)Player.DrawableRuleset).SamplePlayback;

}
