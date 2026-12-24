using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using osu.Game.Rulesets.BmsRuleset.BmsParser;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Practice;

namespace osu.Game.Rulesets.BmsRuleset.Tests.Normal.Practice;

[TestFixture]
public class BmsPracticeGridTest
{
    [Test]
    public void MixedRowsUseOneUniformGridPerMeasure()
    {
        var map = BmsChartParser.Parse(["#BPM 120", "#00011:00010000", "#00012:000100",
            "#00151:0100", "#00151:0000000001", "#00201:000100", "#00231:00010000", "#002D1:00010000"]).TimingMap;
        var grid = BmsPracticeGrid.Create(map);
        Assert.That(map.Measures.Take(3).Select(m => m.PracticeDivisions), Is.EqualTo(new[] { 12, 5, 1 }));
        var lines = grid.VisibleLines(0, 6000, 0).ToArray();
        Assert.That(lines.Count(l => l.Measure == 0), Is.EqualTo(12));
        Assert.That(lines.Count(l => l.Measure == 1), Is.EqualTo(5));
        Assert.That(lines.Count(l => l.Measure == 2), Is.EqualTo(1));
        for (var i = 0; i <= 12; i++)
            Assert.That(grid.Snap(i * 2000d / 12), Is.EqualTo(i * 2000d / 12).Within(1e-8));
        Assert.That(grid.Snap(3600), Is.EqualTo(3600));
        Assert.That(grid.Snap(5000), Is.EqualTo(4000), "Empty measure midpoint ties select the earlier bar.");
    }

    [Test]
    public void MusicalMidpointIncludesItsStopWithAnIrregularMeasureAndBpmChange()
    {
        var map = BmsChartParser.Parse(["#BPM 120", "#00002:0.7", "#STOP01 48", "#BPM01 60",
            "#00011:0001", "#00009:00010000", "#00008:00010000"]).TimingMap;
        var grid = BmsPracticeGrid.Create(map);
        var stop = map.StopEvents.Single();
        var after = map.ProjectPositionToTime(stop.Position, afterStop: true);
        Assert.That(grid.Snap(after - 1), Is.Zero);
        Assert.That(grid.Snap(after), Is.Zero);
        Assert.That(grid.Snap(Math.BitIncrement(after)), Is.EqualTo(map.ProjectPositionToTime(BmsPosition.FromCell(0, 1, 2))));
        Assert.That(grid.Snap(double.MinValue), Is.Zero);
        Assert.That(grid.Snap(double.MaxValue), Is.EqualTo(map.ProjectPositionToTime(map.Measures[^1].EndPosition)));
    }

    [TestCase(1, 127, 127)]
    [TestCase(64, 128, 128)]
    [TestCase(1, 129, 128)]
    [TestCase(11, 12, 128)]
    [TestCase(100003, 100019, 128)]
    public void CapsOnlyPracticeDivisions(int a, int b, int expected)
    {
        var row = "0001" + new string('0', 2 * (b - 2));
        var chart = BmsChartParser.Parse(["#BPM 120", "#STOP01 48", "#00011:" + (a == 1 ? "01" : "0001" + new string('0', 2 * (a - 2))),
            "#00012:" + row, "#00009:" + row, "#00013:01", "#00111:000100"]);
        var map = chart.TimingMap;
        var grid = BmsPracticeGrid.Create(map);
        Assert.That(map.Measures[0].PracticeDivisions, Is.EqualTo(expected));
        Assert.That(map.Measures[1].PracticeDivisions, Is.EqualTo(3));
        var note = chart.HitObjects.Single(n => n.Position == BmsPosition.FromCell(0, 1, b));
        Assert.That(note.StartTime, Is.EqualTo(2000d / b).Within(1e-9));
        Assert.That(map.StopEvents.Single().Position, Is.EqualTo(note.Position));
        Assert.That(map.ProjectPositionToTime(note.Position, afterStop: true), Is.EqualTo(note.StartTime + 500).Within(1e-9));
        var first = map.ProjectPositionToTime(BmsPosition.FromCell(0, 1, expected));
        Assert.That(grid.TryStep(0, true, false, out var next), Is.True);
        Assert.That(next, Is.EqualTo(first).Within(1e-15));
        Assert.That(grid.TryStep(next, false, false, out var previous), Is.True);
        Assert.That(previous, Is.Zero);
        var visible = grid.VisibleLines(0, 2500, 0).ToArray();
        Assert.That(visible.Length, Is.EqualTo(expected + 1));
        Assert.That(visible.Last().Time, Is.EqualTo(2500));
        if (b > 128)
            Assert.That(grid.Snap(note.StartTime), Is.Not.EqualTo(note.StartTime));
    }

    [Test]
    public void CoincidentBarsRemainVisibleAndStepAsOneTimestamp()
    {
        var map = BmsChartParser.Parse(["#BPM 120", "#00102:1e-20", "#00111:0001", "#00211:0001"]).TimingMap;
        var grid = BmsPracticeGrid.Create(map);
        Assert.That(grid.VisibleLines(2000, 4000, 5000).Select(line => (line.Measure, line.Time)),
            Is.EqualTo(new[] { (1, 2000d), (2, 2000d), (3, 4000d) }));
        Assert.That(grid.TryStep(2000, true, false, out var next), Is.True);
        Assert.That(next, Is.EqualTo(3000));
        Assert.That(grid.TryStep(2000, false, false, out var previous), Is.True);
        Assert.That(previous, Is.Zero);
        Assert.That(grid.TryStep(2000, false, true, out var inclusive), Is.True);
        Assert.That(inclusive, Is.EqualTo(2000));
        Assert.That(grid.TryStep(6001, false, false, out var closing), Is.True);
        Assert.That(closing, Is.EqualTo(6000));
        Assert.That(grid.VisibleLines(6001, 7000, 0), Is.Empty);
    }

    [Test]
    public void MissingTimingLeavesFreeSelection()
    {
        var grid = BmsPracticeGrid.Create(null);
        Assert.That(grid.Snap(125), Is.EqualTo(125));
        Assert.That(grid.VisibleLines(0, 500, 1), Is.Empty);
        Assert.That(grid.TryStep(0, true, false, out _), Is.False);
    }

    [TestCase("SUPERVARIATION", "NAM.bms", 37, 5)]
    [TestCase("Destr0yer (by 削除 feat. Nikki Simmons)", "destr0yer_starnother.bms", 37, 32)]
    public void RealChartUsesPlayableNotePrecision(string directory, string file, int measure, int divisions)
    {
        var path = Path.Combine(BmsEmbeddedSongDecoderTest.TestSongsRoot, directory, file);
        var chart = BmsChartParser.Parse(BmsChartParser.ReadAllLines(File.ReadAllBytes(path)), path, _ => 1);
        Assert.That(chart.TimingMap.Measures[measure].PracticeDivisions, Is.EqualTo(divisions));
        var grid = BmsPracticeGrid.Create(chart.TimingMap);
        foreach (var note in chart.HitObjects.Where(n => !n.IsMine && n.Position.MeasureIndex == measure))
            Assert.That(grid.Snap(note.StartTime), Is.EqualTo(note.StartTime).Within(1e-7));
    }
}
