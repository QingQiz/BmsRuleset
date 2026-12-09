using System;
using System.Linq;
using System.Security.Cryptography;
using NUnit.Framework;
using osu.Game.IO;
using osu.Game.Rulesets.BmsRuleset.Beatmaps;
using osu.Game.Rulesets.BmsRuleset.Beatmaps.Objects;
using osu.Game.Rulesets.BmsRuleset.BmsParser;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Configuration;
using osu.Game.Rulesets.BmsRuleset.UI.Gameplay;

namespace osu.Game.Rulesets.BmsRuleset.Tests.Normal.Gameplay;

[TestFixture]
public class BmsScrollVisibilityTest
{
    [Test]
    public void FoldedNotesWaitForTheFirstScreenExitToClear()
    {
        var beatmap = createBeatmap();
        var controller = createController(beatmap);

        controller.Update(1000);
        Assert.That(controller.TimelineEndTime, Is.EqualTo(4000));
        Assert.That(controller.IsTimelineVisible(4000), Is.True, "The first outside row is still processed.");
        Assert.That(controller.IsTimelineVisible(10000), Is.False);

        controller.Update(9000);
        Assert.That(controller.IsTimelineVisible(10000), Is.True);
        controller.Update(1000);
        Assert.That(controller.IsTimelineVisible(10000), Is.False, "Rewinding must restore the earlier barrier.");
    }

    [Test]
    public void ScreenExitIncludesTimingRowsWithoutNotesAndAllowsExactTopEdge()
    {
        var beatmap = createBeatmap();
        var visibility = new BmsScrollVisibility(beatmap, beatmap.TimingMap!);

        Assert.That(visibility.GetEndTime(0, 0, 1d / 2000), Is.EqualTo(4000));
        Assert.That(visibility.GetEndTime(0, 0, 1d / 4000), Is.EqualTo(14000));
    }

    [Test]
    public void SpeedAndConstantScrollChangesRefreshTheBarrier()
    {
        var controller = createController(createBeatmap());
        controller.Update(1000);
        Assert.That(controller.IsTimelineVisible(10000), Is.False);

        controller.SetConfiguredScrollSpeed(3);
        Assert.That(controller.IsTimelineVisible(10000), Is.True);
        controller.SetConfiguredScrollSpeed(8);
        Assert.That(controller.IsTimelineVisible(10000), Is.False);

        controller.SetPlaybackRate(3);
        Assert.That(controller.IsTimelineVisible(10000), Is.True);
        controller.SetPlaybackRate(1);
        Assert.That(controller.IsTimelineVisible(10000), Is.False);

        controller.ConstantScrollActive = true;
        controller.Update(1000);
        Assert.That(controller.TimelineEndTime, Is.EqualTo(double.PositiveInfinity));
        controller.ConstantScrollActive = false;
        controller.Update(1000);
        Assert.That(controller.IsTimelineVisible(10000), Is.False);
    }

    [Test]
    public void ValidEarlierAppearancesSurviveAReverseExcursion()
    {
        var beatmap = createBeatmap();
        beatmap.TimingMap = new BmsTimingMap([], [new BmsBpmEvent(default, 120, 0)], [],
            [new BmsScrollEvent(BmsPosition.FromPulse(2), -1, 0), new BmsScrollEvent(BmsPosition.FromPulse(4), 1, 1)], [], 120);
        beatmap.HitObjects = [new BmsNote { StartTime = 2500 }];
        var controller = createController(beatmap);

        foreach (var time in new[] { 0, 1000, 1500, 2000, 2500, 0 })
        {
            controller.Update(time);
            Assert.That(controller.IsTimelineVisible(2500), Is.True, $"time={time}");
        }
    }

    [TestCase(0, double.PositiveInfinity)]
    [TestCase(-0.001, 8000)]
    public void ZeroAndNegativeSpeedUseTheProjectedTopEdge(double scale, double expectedEnd)
    {
        var beatmap = createBeatmap();
        var visibility = new BmsScrollVisibility(beatmap, beatmap.TimingMap!);
        Assert.That(visibility.GetEndTime(5000, 3000, scale), Is.EqualTo(expectedEnd));
    }

    [Test]
    public void StopKeepsTheSameBarrierUntilScrollingResumes()
    {
        var beatmap = createBeatmap();
        beatmap.TimingMap = new BmsTimingMap([], [new BmsBpmEvent(default, 120, 0)],
            [new BmsStopEvent(BmsPosition.FromPulse(2), 2000, 192, 120, 0)],
            [new BmsScrollEvent(BmsPosition.FromPulse(8), -1, 0), new BmsScrollEvent(BmsPosition.FromPulse(16), 1, 1)], [], 120);
        var controller = createController(beatmap);
        controller.Update(1000);
        var end = controller.TimelineEndTime;
        controller.Update(2999);
        Assert.That(controller.TimelineEndTime, Is.EqualTo(end));
    }

    [Test]
    public void PrisonBreakerDoesNotRevealTheLaterReverseSectionAtTheStart()
    {
        var resource = typeof(BmsScrollVisibilityTest).Assembly.GetManifestResourceNames()
            .Single(n => n.EndsWith("99_outlaw_prison_breaker.bms", StringComparison.Ordinal));
        using var stream = typeof(BmsScrollVisibilityTest).Assembly.GetManifestResourceStream(resource)!;
        using var reader = new LineBufferedReader(stream);
        var decoded = new BmsBeatmapDecoder().Decode(reader);
        var beatmap = (BmsBeatmap)new BmsBeatmapConverter(decoded, new BmsRuleset())
        {
            ReferenceBpmMode = BmsReferenceBpmMode.StartBpm,
        }.Convert();
        var controller = createController(beatmap);
        var folded = beatmap.HitObjects.Single(n => n.Column == 1 && n.StartTime > 9900 && n.StartTime < 10000);

        controller.Update(2000);
        Assert.That(Math.Abs(folded.ScrollPositionAtStartTime - controller.CurrentScrollPosition), Is.LessThan(controller.ScrollRange),
            "The folded note would pass the old coordinate-only visibility check.");
        Assert.That(controller.IsTimelineVisible(folded.StartTime), Is.False);

        controller.Update(folded.StartTime - 1);
        Assert.That(controller.IsTimelineVisible(folded.StartTime), Is.True);
    }

    [Test]
    public void LabyrinthKeepsTheDropInsideItsWallsAndTheLaterChordOnScreen()
    {
        const string resource_name = "osu.Game.Rulesets.BmsRuleset.Tests.Resources.bms_test_songs._trange_Attraktor._00_strange_labyrinth.bms";
        using var stream = typeof(BmsScrollVisibilityTest).Assembly.GetManifestResourceStream(resource_name)!;
        Assert.That(Convert.ToHexStringLower(SHA256.HashData(stream)), Is.EqualTo("a34152fba011d3c55a6545c1d711f1546db618e29714f0953a11265d1f730a01"));

        stream.Position = 0;
        using var reader = new LineBufferedReader(stream);
        static int unexpectedBranch(int max) => throw new AssertionException($"Unexpected RANDOM {max} in Labyrinth.");
        var decoded = new BmsBeatmapDecoder(unexpectedBranch).Decode(reader);
        var beatmap = (BmsBeatmap)new BmsBeatmapConverter(decoded, new BmsRuleset())
        {
            BranchRandomValueSelector = unexpectedBranch,
            ReferenceBpmMode = BmsReferenceBpmMode.StartBpm,
        }.Convert();
        var map = beatmap.TimingMap!;
        var controller = createController(beatmap);
        var playable = beatmap.HitObjects.Where(n => n is not BmsLandmine).ToArray();

        // Integrating the source cell distances times #SCROLL at reference BPM 145
        // puts the first four taps on one row, between the two walls in each lane.
        controller.Update(55000);
        Assert.That(controller.TimelineEndTime, Is.EqualTo(61372.856740).Within(0.000001));
        var drop = playable.Skip(342).Take(4).ToArray();
        Assert.That(drop.Select(note => note.Column), Is.EqualTo(new[] { 6, 5, 4, 3 }));
        for (var i = 0; i < drop.Length; i++)
        {
            var note = drop[i];
            Assert.That(note.StartTime, Is.EqualTo(55165.958533 + i * 15000d / 145).Within(0.000001));
            Assert.That(controller.IsTimelineVisible(note.StartTime), Is.True);
            Assert.That(note.ScrollPositionAtStartTime - controller.CurrentScrollPosition, Is.EqualTo(90.517241).Within(0.001));
            var walls = beatmap.InvisibleNotes
                .Where(n => n.Column == note.Column && n.StartTime >= controller.DisplayTime && controller.IsTimelineVisible(n.StartTime))
                .Select(n => n.ScrollPositionAtStartTime - note.ScrollPositionAtStartTime).ToArray();
            Assert.That(walls.Where(offset => offset < 0).Max(), Is.EqualTo(-35.33).Within(0.02));
            Assert.That(walls.Where(offset => offset > 0).Min(), Is.EqualTo(i == 0 ? 35.43 : 35.34).Within(0.02));
        }

        // After judgement 758, #18912 and #18918 sit halfway between the
        // corresponding hidden notes in #188 and #189, above the judgement line.
        controller.Update(105300);
        Assert.That(controller.TimelineEndTime, Is.EqualTo(106476.314895).Within(0.000001));
        var chord = playable.Skip(758).Take(2).ToArray();
        Assert.That(chord.Select(note => note.Column), Is.EqualTo(new[] { 2, 6 }));
        foreach (var note in chord)
        {
            Assert.That(note.StartTime, Is.EqualTo(105441.832136).Within(0.000001));
            Assert.That(controller.IsTimelineVisible(note.StartTime), Is.True);
            Assert.That(note.ScrollPositionAtStartTime - controller.CurrentScrollPosition, Is.EqualTo(344.855888).Within(0.001));
            var markers = beatmap.InvisibleNotes.Where(n => n.Column == note.Column && n.StartTime > 105300 && n.StartTime < 105600);
            Assert.That(markers.Select(n => n.ScrollPositionAtStartTime - note.ScrollPositionAtStartTime),
                Is.EqualTo(new[] { -58.028017, 58.028017 }).Within(0.001));
        }

        // At #172 7/8, the scratch hold spans 1/2400 of a five-beat measure.
        // Its head starts SCROLL +240 and its LNOBJ tail starts SCROLL -238.
        var hold = playable.OfType<BmsLongNote>().Single(n => n.Column == 0 && n.StartTime > 93028 && n.StartTime < 93029);
        Assert.That(hold.StartTime, Is.EqualTo(93028.038515416).Within(0.000001));
        Assert.That(hold.Duration, Is.EqualTo(5d / 2400 * 60000 / 14500145).Within(1e-10));
        Assert.That(map.GetScrollFactorAtTime(hold.StartTime), Is.EqualTo(240));
        Assert.That(map.GetScrollFactorAtTime(hold.EndTime), Is.EqualTo(-238));
        Assert.That(hold.ScrollPositionAtStartTime, Is.EqualTo(2434893.480603).Within(0.00001));
        Assert.That(hold.ScrollPositionAtEndTime - hold.ScrollPositionAtStartTime,
            Is.EqualTo(5d / 2400 * 240 * 60000 / 145).Within(0.00001));
    }

    private static BmsGameplayScrollController createController(BmsBeatmap beatmap)
    {
        var controller = new BmsGameplayScrollController(beatmap.TimingMap);
        controller.InitializeVisibility(beatmap);
        return controller;
    }

    private static BmsBeatmap createBeatmap() => new()
    {
        TimingMap = new BmsTimingMap(Enumerable.Range(0, 8).Select(i => new BmsMeasureInfo(i, BmsPosition.FromPulse(i * 4), BmsPosition.FromPulse(4))),
            [new BmsBpmEvent(default, 120, 0)], [],
            [new BmsScrollEvent(BmsPosition.FromPulse(8), -1, 0), new BmsScrollEvent(BmsPosition.FromPulse(16), 1, 1)], [], 120),
        HitObjects = [new BmsNote { StartTime = 10000 }],
    };
}
