#nullable enable
using System.Linq;
using NUnit.Framework;
using osu.Framework.Timing;
using osu.Game.Beatmaps;
using osu.Game.Replays.Legacy;
using osu.Game.IO.Serialization;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Configuration;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Mods.Profiles;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Replays;
using osu.Game.Rulesets.BmsRuleset.IO.Input;
using osu.Game.Rulesets.Replays;
using osu.Game.Rulesets.Replays.Types;
using osu.Game.Scoring;

namespace osu.Game.Rulesets.BmsRuleset.Tests.Normal.Replay;

[TestFixture]
public partial class BmsReplayFrameTest
{
    [Test]
    public void TestManiaLaneStatesAndSameTimeRelease()
    {
        var native = new Score { Replay = { Frames = [new LaneMaskFrame(10, 127), new LaneMaskFrame(20.5, 64), new LaneMaskFrame(20.5, 65), new LaneMaskFrame(30, 0)] } };
        var info = new ScoreInfo(ruleset: new BmsRuleset().RulesetInfo) { TotalScore = 950000 };
        var converted = ManiaScoreConversion.ConvertReplay(native, info, new Beatmap())!;
        var frames = converted.Replay.Frames.Cast<BmsReplayFrame>().ToArray();
        Assert.That(frames.Select(frame => frame.Time), Is.EqualTo(new[] { 10, 20.5, 20.5, 30 }));
        Assert.That(frames[0].Actions, Is.EqualTo(new[] { BmsAction.Key1, BmsAction.Key2, BmsAction.Key3, BmsAction.Key4, BmsAction.Key5, BmsAction.Key6, BmsAction.Key7 }));
        Assert.That(frames[1].Actions, Is.EqualTo(new[] { BmsAction.Key7 }));
        Assert.That(frames[2].Actions, Is.EqualTo(new[] { BmsAction.Key1, BmsAction.Key7 }));
        Assert.That(frames[3].Actions, Is.Empty);
        Assert.That(converted.ScoreInfo, Is.Not.SameAs(info));
        Assert.That(converted.ScoreInfo.TotalScore, Is.EqualTo(info.TotalScore));
        Assert.That(native.Replay.Frames, Has.All.TypeOf<LaneMaskFrame>());
    }

    private sealed class LaneMaskFrame(double time, int mask) : ReplayFrame(time), IConvertibleReplayFrame
    {
        public LegacyReplayFrame ToLegacy(IBeatmap beatmap) => new(Time, mask, null, ReplayButtonState.None);

        public void FromLegacy(LegacyReplayFrame currentFrame, IBeatmap beatmap, ReplayFrame? lastFrame = null) => throw new System.NotSupportedException();
    }

    [Test]
    public void TestReplayFrameContainsOnlyTimeAndActions()
    {
        var original = new BmsReplayFrame(1234.125, BmsAction.Key1, BmsAction.ScratchReverse);
        var deserialised = original.Serialize().Deserialize<BmsReplayFrame>();
        Assert.That(deserialised.Time, Is.EqualTo(original.Time));
        Assert.That(deserialised.Actions, Is.EqualTo(original.Actions));
    }

    [Test]
    public void TestRecorderStoresAlgorithmOnFirstInput([Values] BmsJudgementAlgorithm algorithm)
    {
        var score = new Score();
        using var recorder = new BmsReplayRecorder(score, algorithm) { Clock = new FramedClock(new ManualClock()) };
        recorder.RecordAction(0, BmsAction.Key1, true);
        recorder.RecordAction(0, BmsAction.Key1, false);
        var first = (BmsReplayFrame)score.Replay.Frames[0];
        var second = (BmsReplayFrame)score.Replay.Frames[1];
        Assert.That(first.Algorithm, Is.EqualTo(algorithm));
        Assert.That(second.Algorithm, Is.EqualTo(BmsJudgementAlgorithm.Combo));
        Assert.That(score.ScoreInfo.Mods, Is.Empty);
        Assert.That(first.Actions, Is.EqualTo((BmsAction[])[BmsAction.Key1]));
        Assert.That(second.Actions, Is.Empty);
    }

    [Test]
    public void TestRecorderOmitsIdleSamplesAndPreservesSameTimeChanges()
    {
        var source = new ManualClock { CurrentTime = -0.0005 };
        var clock = new FramedClock(source);
        clock.ProcessFrame();
        var score = new Score();
        using var recorder = new BmsReplayRecorder(score) { Clock = clock };
        recorder.RecordFrame(false);
        source.CurrentTime = 500;
        clock.ProcessFrame();
        recorder.RecordFrame(false);
        recorder.RecordAction(1_000_125, BmsAction.Key1, true);
        recorder.RecordAction(1_000_125, BmsAction.Key1, false);
        recorder.RecordAction(1_000_125, BmsAction.Key1, true);
        source.CurrentTime = 2500.0004;
        clock.ProcessFrame();
        recorder.RecordFrame(false);
        var restored = BmsTestReplayArchive.RoundTrip(score.DeepClone(), json =>
        {
            var payload = Newtonsoft.Json.Linq.JObject.Parse(json);
            Assert.That((int)payload["version"]!, Is.EqualTo(6));
            var times = payload["frames"]!.Select(frame => frame["time"]!).ToArray();
            Assert.That(times.All(time => time.Type == Newtonsoft.Json.Linq.JTokenType.Integer), Is.True);
            Assert.That(times.Select(time => (long)time), Is.EqualTo(new long[] { -1, 1000125, 1000125, 1000125, 2500000 }));
            return json;
        });
        var frames = restored.Replay.Frames.Cast<BmsReplayFrame>().ToArray();
        Assert.That(frames.Select(frame => frame.Time), Is.EqualTo(new[] { -0.001, 1000.125, 1000.125, 1000.125, 2500 }));
        Assert.That(frames.Select(frame => frame.Actions.Count), Is.EqualTo(new[] { 0, 1, 0, 1, 1 }));
    }
}
