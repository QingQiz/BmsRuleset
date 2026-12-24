using System.Linq;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Graphics.Animations;
using osu.Framework.Graphics.Containers;
using osu.Framework.Testing;
using osu.Game.Beatmaps;
using osu.Game.Graphics.Containers;
using osu.Game.Overlays.SkinEditor;
using osu.Game.Rulesets.BmsRuleset.Beatmaps;
using osu.Game.Rulesets.BmsRuleset.Beatmaps.Objects;
using osu.Game.Rulesets.BmsRuleset.BmsParser;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Replays;
using osu.Game.Rulesets.BmsRuleset.IO.Input;
using osu.Game.Rulesets.BmsRuleset.UI.Gameplay;
using osu.Game.Rulesets.BmsRuleset.UI.HudComponents;
using osu.Game.Rulesets.Scoring;
using osu.Game.Skinning;
using osu.Game.Tests.Visual;
using RhythmEngine.Profiles.Common;

namespace osu.Game.Rulesets.BmsRuleset.Tests.Visualize;

[HeadlessTest]
public partial class TestSceneBmsConditionalDisplay : BmsPlayerTestScene
{
    [Cached]
    private readonly SkinEditorOverlay skinEditor = new(new ScalingContainer());

    private SkinnableContainer hud => Player.HUDOverlay.ChildrenOfType<SkinnableContainer>().Single(c => c.Lookup.Lookup == GlobalSkinnableContainers.Playfield);

    protected override TestPlayer CreatePlayer(Ruleset ruleset) => CreateBmsPlayer(_ =>
    [
        new BmsReplayFrame(0),
        new BmsReplayFrame(960, BmsAction.Key1, BmsAction.Key2), new BmsReplayFrame(970),
        new BmsReplayFrame(990, BmsAction.Key1), new BmsReplayFrame(1000),
        new BmsReplayFrame(1230, BmsAction.Key1), new BmsReplayFrame(1240),
        new BmsReplayFrame(1300, BmsAction.Key1), new BmsReplayFrame(1310),
        new BmsReplayFrame(2000, BmsAction.Key1), new BmsReplayFrame(2010),
        new BmsReplayFrame(2970, BmsAction.Key1), new BmsReplayFrame(3490),
        new BmsReplayFrame(3970, BmsAction.Key1), new BmsReplayFrame(4510),
        new BmsReplayFrame(10000),
    ]);

    protected override IBeatmap CreateBeatmap(RulesetInfo ruleset)
    {
        var beatmap = new BmsBeatmap
        {
            LayoutVariant = BmsLayoutVariant.Bme7K,
            Rank = 2,
            HitObjects =
            [
                new BmsNote { StartTime = 930, Column = 2 },
                new BmsNote { StartTime = 1000, Column = 1 },
                new BmsNote { StartTime = 1070, Column = 1 },
                new BmsNote { StartTime = 1200, Column = 1 },
                new BmsNote { StartTime = 1300, Column = 1 },
                new BmsNote { StartTime = 2400, Column = 1 },
                new BmsLongNote { StartTime = 3000, Duration = 500, Column = 1, Kind = KeyNoteKind.Hold },
                new BmsLongNote { StartTime = 4000, Duration = 500, Column = 1, Kind = KeyNoteKind.ReleaseHold },
                new BmsNote { StartTime = 10000, Column = 1 },
            ],
        };
        BmsTestBeatmaps.SetupBeatmapInfo(beatmap, ruleset);
        return beatmap;
    }

    [Test]
    public void TestIndependentTriggersAndLifetimes()
    {
        var fast = new BmsConditionalDisplay
        {
            Lane = { Value = (int)BmsAction.Key1 },
            Grade = { Value = HitResult.Great },
            Range = { Value = BmsConditionalDisplay.JudgementRange.AtOrBelow },
            Direction = { Value = BmsTimingDirection.Fast },
            HideOnMismatch = { Value = true },
            Image = { Value = "animation:lightingL" },
        };
        var slow = new BmsConditionalDisplay
        {
            Direction = { Value = BmsTimingDirection.Slow },
            Image = { Value = "file:j-good.png" },
        };
        var grade = new BmsConditionalDisplay
        {
            Grade = { Value = HitResult.Good },
            Image = { Value = "file:j-good.png" },
        };

        AddStep("load replay", LoadPlayer);
        AddUntilStep("HUD loaded", () => Player.IsLoaded && Player.Alpha == 1 && hud.ComponentsLoaded);
        AddStep("add three independent displays", () =>
        {
            SeekReplayInFrames(500);
            hud.Add(fast);
            hud.Add(slow);
            hud.Add(grade);
        });
        AddUntilStep("six frames ready", () => fast.ChildrenOfType<TextureAnimation>().Any(a => a.FrameCount == 6));
        AddStep("preview in skin editor", () => skinEditor.State.Value = Visibility.Visible);
        AddAssert("preview is visible while paused", () => fast.Alpha == 1 && slow.Alpha == 1 && !animation().IsPlaying);
        AddStep("close skin editor", () => skinEditor.State.Value = Visibility.Hidden);
        AddAssert("preview is cleared", () => fast.Alpha == 0 && slow.Alpha == 0);
        AddStep("simultaneous early key 1 and late key 2", () => SeekReplayInFrames(960));
        AddAssert("opposite directions coexist, exact GOOD stays hidden", () => fast.Alpha == 1 && slow.Alpha == 1 && grade.Alpha == 0);
        AddStep("refresh Stage layout during animation", () => Playfield.RefreshStageSkin());
        AddStep("advance one frame", () => SeekReplayInFrames(980));
        AddAssert("Stage refresh preserves the second frame at 20 ms", () => fast.Alpha == 1 && animation().CurrentFrameIndex == 1);
        AddStep("early GOOD retriggers the sequence", () => SeekReplayInFrames(990));
        AddAssert("both grade filters match, animation restarted", () => grade.Alpha == 1 && animation().CurrentFrameIndex == 0);
        AddStep("reach last animation frame", () => SeekReplayInFrames(1089));
        AddAssert("sequence is still visible", () => fast.Alpha == 1 && animation().CurrentFrameIndex == 5);
        AddStep("finish six frames at exactly 100 ms", () => SeekReplayInFrames(1090));
        AddAssert("only static images remain", () => !fast.IsPresent && !animation().IsPlaying && slow.Alpha == 1 && grade.Alpha == 1);
        AddStep("reach first static expiry", () => SeekReplayInFrames(1160));
        AddAssert("each static image lasts 200 ms", () => slow.Alpha == 0 && grade.Alpha == 1);
        AddStep("hide on mismatch and play late GREAT", () =>
        {
            slow.HideOnMismatch.Value = true;
            SeekReplayInFrames(1230);
        });
        AddAssert("late hit shows only SLOW", () => slow.Alpha == 1 && fast.Alpha == 0 && grade.Alpha == 0);
        AddStep("play an exact hit", () => SeekReplayInFrames(1300));
        AddAssert("zero offset hides SLOW without showing FAST", () => slow.Alpha == 0 && fast.Alpha == 0);
        AddStep("watch empty inputs", () =>
        {
            grade.Grade.Value = HitResult.Miss;
            SeekReplayInFrames(2000);
        });
        AddAssert("empty POOR has no direction", () => grade.Alpha == 1 && fast.Alpha == 0 && slow.Alpha == 0);
        AddStep("seek into an earlier trigger window", () => Player.GameplayClockContainer.Seek(970));
        AddUntilStep("seek clears the HUD without replaying triggers", () => Player.DrawableRuleset.FrameStableClock.CurrentTime == 970
            && grade.Alpha == 0 && fast.Alpha == 0 && slow.Alpha == 0);

        TextureAnimation animation() => fast.ChildrenOfType<TextureAnimation>().Single();
    }

    [Test]
    public void TestHoldSettlementDirections()
    {
        var fast = new BmsConditionalDisplay
        {
            Grade = { Value = HitResult.Great },
            Range = { Value = BmsConditionalDisplay.JudgementRange.AtOrAbove },
            Direction = { Value = BmsTimingDirection.Fast },
            Image = { Value = "file:j-good.png" },
        };
        var slow = new BmsConditionalDisplay
        {
            Direction = { Value = BmsTimingDirection.Slow },
            Image = { Value = "file:j-good.png" },
        };
        AddStep("load holds", LoadPlayer);
        AddUntilStep("HUD loaded", () => Player.IsLoaded && Player.Alpha == 1 && hud.ComponentsLoaded);
        AddStep("watch both directions", () =>
        {
            SeekReplayInFrames(2800);
            hud.Add(fast);
            hud.Add(slow);
        });
        AddStep("press ordinary hold early", () => SeekReplayInFrames(2970));
        AddAssert("head is deferred", () => fast.Alpha == 0 && slow.Alpha == 0);
        AddStep("settle ordinary hold", () => SeekReplayInFrames(3490));
        AddAssert("combined judgement appears once", () => fast.Alpha == 1 && slow.Alpha == 0);
        AddStep("press charge note early", () => SeekReplayInFrames(3970));
        AddAssert("early head triggers immediately", () => fast.Alpha == 1 && slow.Alpha == 0);
        AddStep("release charge note late", () => SeekReplayInFrames(4510));
        AddAssert("late tail triggers independently", () => fast.Alpha == 0 && slow.Alpha == 1);
    }
}
