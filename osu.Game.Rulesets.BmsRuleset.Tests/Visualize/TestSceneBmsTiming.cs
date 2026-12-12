#nullable enable
using System;
using System.Linq;
using NUnit.Framework;
using osu.Game.Beatmaps;
using osu.Game.Rulesets.BmsRuleset.Beatmaps;
using osu.Game.Rulesets.BmsRuleset.Beatmaps.Objects;
using osu.Game.Rulesets.BmsRuleset.BmsParser;
using osu.Game.Rulesets.BmsRuleset.UI.Gameplay;
using osu.Game.Rulesets.BmsRuleset.UI.Gameplay.Drawables.Objects;
using osu.Game.Tests.Visual;

namespace osu.Game.Rulesets.BmsRuleset.Tests.Visualize;

[TestFixture]
public partial class TestSceneBmsTiming : BmsPlayerTestScene
{
    private float normalSpeedSpacing;
    private string currentChart = timing_chart;

    protected override TestPlayer CreatePlayer(Ruleset ruleset)
        => CreateBmsPlayer(BmsTestReplays.CreateAutoPlayFrames);

    protected override IBeatmap CreateBeatmap(RulesetInfo ruleset)
    {
        var beatmap = BmsTestBeatmaps.CreateBeatmapFromChart(currentChart);
        BmsTestBeatmaps.SetupBeatmapInfo(beatmap, ruleset, endPadding: 3000);
        return beatmap;
    }

    private void seekToCell(int measure, int quarter = 0, double leadTime = 600) =>
        Player.GameplayClockContainer.Seek(timeAtCell(measure, quarter) - leadTime);

    private double timeAtCell(int measure, int quarter = 0) =>
        ((BmsBeatmap)Player.GameplayState.Beatmap).TimingMap!.ProjectPositionToTime(BmsPosition.FromCell(measure, quarter, 4));

    private const string timing_chart =
        """
        #TITLE Argon Timing Visual
        #ARTIST BMS Ruleset Test
        #BPM 130
        #BPM01 260
        #BPM02 65
        #BPM03 0.25
        #BPM04 1000000
        #BPM05 0
        #STOP01 384
        #LNTYPE 1

        #00111:01000000
        #00112:00010000
        #00113:00000100
        #00114:00000001
        #00118:00000100
        #00119:00000001

        #00208:01
        #00251:01000001
        #00213:00010000
        #00214:00000100
        #00215:00000001
        #00218:01000100

        #00309:01
        #00311:01000000
        #00312:00010000
        #00313:00000100
        #00314:00000001
        #00319:00000100

        #00408:02
        #00458:01000001
        #00411:01000000
        #00412:00010000
        #00413:00000100
        #00414:00000001
        #00415:01000100

        #00511:01000100
        #00512:00010001
        #00513:00000100
        #00514:00000001
        #00518:01000100
        #00519:00010001

        #00608:04
        #00611:01000100
        #00612:00010001
        #00618:01000100

        #00708:05
        #00713:01000100
        #00714:00010001
        #00719:01000100

        #00808:03
        #00811:01000000
        #00812:00010000
        #00813:00000100
        #00814:00000001
        """;

    private DrawableBmsHitObject? getCrossSpeedLongNote()
        => Playfield.AllColumnAliveObjects()
            .OfType<DrawableBmsHitObject>()
            .FirstOrDefault(d => d.HitObject is BmsLongNote && d.HitObject.StartTime == timeAtCell(2));

    // ── Negative BPM (reverse scroll) ──────────────────────────────────────

    private const string negative_bpm_chart =
        """
        #TITLE Negative BPM Timing Visual
        #ARTIST BMS Ruleset Test
        #BPM 130
        #BPM01 -130
        #LNTYPE 1

        #00111:0100000000000000
        #00112:0001000000000000

        #00211:0100000000000000
        #00212:0001000000000000

        #00308:01
        #00311:0100000000000000
        #00312:0001000000000000

        #00411:0100000000000000
        #00412:0001000000000000
        """;

    [Test]
    public void TestArgonTimingScroll()
    {
        AddStep("load Argon player", LoadPlayer);
        AddUntilStep("player loaded", () => Player.IsLoaded && Player.Alpha == 1);
        AddAssert("beatmap loaded", () => Player.LoadedBeatmapSuccessfully);
        AddAssert("loaded bms drawable ruleset", () => Player.DrawableRuleset, Is.TypeOf<BmsDrawableRuleset>);
        AddAssert("loaded bms playfield", () => Player.DrawableRuleset.Playfield, Is.TypeOf<BmsPlayfield>);
        AddUntilStep("bms stage loaded", () => Playfield.Stage.IsLoaded);
        AddStep("seek normal BPM", () => seekToCell(1));
        AddUntilStep("measure lines visible", () => Playfield.Stage.MeasureLineArea.Count, () => Is.GreaterThan(0));
        AddUntilStep("normal notes visible", () => Playfield.AllColumnAliveObjects().Count(), () => Is.GreaterThan(0));
        AddUntilStep("normal speed spacing measurable", () => Playfield.SpacingBetweenTimes(timeAtCell(1), timeAtCell(1, 1), excludeLongNotes: true), () => Is.GreaterThan(1));
        AddStep("capture normal speed spacing", () => normalSpeedSpacing = Playfield.SpacingBetweenTimes(timeAtCell(1), timeAtCell(1, 1), excludeLongNotes: true));

        AddStep("increase scroll speed", () => Playfield.ScrollController.AdjustScrollSpeed(0.5));
        AddAssert("scroll speed increased", () => Playfield.ScrollController.ScrollSpeed, () => Is.GreaterThan(8));
        AddUntilStep("spacing increased", () => Playfield.SpacingBetweenTimes(timeAtCell(1), timeAtCell(1, 1), excludeLongNotes: true), () => Is.GreaterThan(normalSpeedSpacing));
        AddStep("decrease scroll speed", () => Playfield.ScrollController.AdjustScrollSpeed(-0.5));
        AddAssert("scroll speed restored", () => Playfield.ScrollController.ScrollSpeed, () => Is.EqualTo(8).Within(0.001));

        AddStep("seek fast BPM", () => seekToCell(2));
        AddUntilStep("fast notes visible", () => Playfield.AllColumnAliveObjects().Count(), () => Is.GreaterThan(0));
        AddUntilStep("cross-speed LN held", () => getCrossSpeedLongNote()?.Judged == false);
        AddAssert("cross-speed LN body above line",
            () => BmsPlayfieldAssertions.BottomOf(getCrossSpeedLongNote()!),
            () => Is.LessThanOrEqualTo(Playfield.JudgementLineY() + 1));

        AddStep("seek STOP freeze", () =>
        {
            var beatmap = (BmsBeatmap)Player.GameplayState.Beatmap;
            var stop = beatmap.TimingMap!.StopEvents[0];
            Player.GameplayClockContainer.Seek(beatmap.TimingMap.ProjectPositionToTime(stop.Position) + stop.Duration / 2);
        });
        AddUntilStep("stop notes visible", () => Playfield.AllColumnAliveObjects().Count(), () => Is.GreaterThan(0));

        AddStep("seek slow BPM", () => seekToCell(4));
        AddUntilStep("slow notes visible", () => Playfield.AllColumnAliveObjects().Count(), () => Is.GreaterThan(0));

        AddStep("seek post-LN note", () => seekToCell(5, 2));
        AddUntilStep("post-LN note alive", () => Playfield.GetAliveObjectAtTime(timeAtCell(5, 2), excludeLongNotes: true) != null);
        AddAssert("post-LN note approaches from above",
            () => BmsPlayfieldAssertions.TopOf(Playfield.GetAliveObjectAtTime(timeAtCell(5, 2), excludeLongNotes: true)!),
            () => Is.LessThanOrEqualTo(Playfield.JudgementLineY() + 1));

        AddStep("seek extreme BPM", () => seekToCell(6, leadTime: 20));
        AddUntilStep("extreme BPM notes visible", () => Playfield.AllColumnAliveObjects().Count(), () => Is.GreaterThan(0));

        AddStep("seek zero BPM fallback", () => seekToCell(7, leadTime: 20));
        AddUntilStep("zero BPM fallback notes visible", () => Playfield.AllColumnAliveObjects().Count(), () => Is.GreaterThan(0));

        AddStep("seek sub-1 BPM", () => seekToCell(8, leadTime: 200));
        AddUntilStep("sub-1 BPM notes visible", () => Playfield.AllColumnAliveObjects().Count(), () => Is.GreaterThan(0));
    }

    [Test]
    public void TestNegativeBpmTiming()
    {
        AddStep("switch to negative BPM chart", () => currentChart = negative_bpm_chart);
        AddStep("load player", LoadPlayer);
        AddUntilStep("player loaded", () => Player.IsLoaded && Player.Alpha == 1);
        AddAssert("beatmap loaded", () => Player.LoadedBeatmapSuccessfully);

        AddAssert("BPM event parsed", () =>
        {
            var bm = (BmsBeatmap)Player.GameplayState.Beatmap;
            return bm.TimingMap!.BpmEvents.Any(e => e.Bpm < 0);
        });

        AddAssert("negative BPM uses abs for timing", () =>
        {
            const double measure_ms = 60000d / 130 * 4;
            return Math.Abs(timeAtCell(1) - timeAtCell(0) - measure_ms) < 1
                   && Math.Abs(timeAtCell(4) - timeAtCell(3) - measure_ms) < 1;
        });

        AddAssert("negative BPM reverses scroll direction", () =>
        {
            var bm = (BmsBeatmap)Player.GameplayState.Beatmap;
            var timingMap = bm.TimingMap!;

            // Before change (+130): scroll advances forward.
            var posBefore = timingMap.GetScrollPositionAtTime(1000);
            var posLater = timingMap.GetScrollPositionAtTime(5000);
            if (posLater <= posBefore) return false;

            var posAtChange = timingMap.GetScrollPositionAtTime(5600);
            var posAfter = timingMap.GetScrollPositionAtTime(6600);
            return posAfter < posAtChange;
        });
    }
}
