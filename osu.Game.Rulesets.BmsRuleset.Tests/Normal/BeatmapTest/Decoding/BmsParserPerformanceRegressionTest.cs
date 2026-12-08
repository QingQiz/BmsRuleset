using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using NUnit.Framework;
using osu.Game.Rulesets.BmsRuleset.BmsParser;

namespace osu.Game.Rulesets.BmsRuleset.Tests.Normal.BeatmapTest.Decoding;

[TestFixture]
public class BmsParserPerformanceRegressionTest
{
    [Test]
    public void CellsShareKeysAcrossRowDivisionsAndMeasureBoundaries()
    {
        var position = BmsPosition.FromCell(37, 2, 5);
        var closing = BmsPosition.FromCell(37, 5, 5);
        var cells = new Dictionary<BmsPosition, int> { [position] = 1, [closing] = 2 };
        Assert.That(cells[BmsPosition.FromCell(37, 4, 10)], Is.EqualTo(1));
        Assert.That(cells[BmsPosition.FromCell(38)], Is.EqualTo(2));
        Assert.That(BmsPosition.FromCell(37, 3 << 27, 1 << 30), Is.EqualTo(BmsPosition.FromCell(37, 9, 24)));

        var justBeforeClosing = BmsPosition.FromCell(37, int.MaxValue - 1, int.MaxValue);
        Assert.That(position, Is.LessThan(justBeforeClosing));
        Assert.That(justBeforeClosing, Is.LessThan(closing));
        Assert.That(justBeforeClosing.FractionToEnd, Is.EqualTo(1d / int.MaxValue));
    }

    [TestCase("dense")]
    [TestCase("timing")]
    [TestCase("longnotes")]
    public void GeneratedChartKeepsPlayableTimingsConsistentWithImportSummary(string scenario)
    {
        var lines = CreateChart(scenario);
        var parsed = BmsChartParser.Parse(lines, "fixture.bme", _ => 1);
        var summary = BmsChartParser.ParseImportSummary(Encoding.UTF8.GetBytes(string.Join('\n', lines)), "fixture.bme", _ => 1);
        Assert.That(summary.TotalObjectCount, Is.EqualTo(parsed.HitObjects.Count));
        Assert.That(summary.StarRatingNoteTimings.Select(n => (n.Column, n.StartTime, n.EndTime)),
            Is.EquivalentTo(parsed.HitObjects.Where(n => !n.IsMine).Select(n => (n.Column, n.StartTime, n.StartTime + n.Duration))));
    }

    [Test]
    public void LayeredPmsChannelsReplaceOnlyCoincidentCellsOnTheMappedLane()
    {
        string[] lines = ["#BPM 120", "#00119:0102", "#00219:04", "#00123:00000305"];
        var chart = BmsChartParser.Parse(lines, "chart.pms");
        var summary = BmsChartParser.ParseImportSummary(Encoding.UTF8.GetBytes(string.Join('\n', lines)), "chart.pms");

        Assert.That(chart.HitObjects.Select(note => (note.Column, note.SampleKey, note.StartTime)),
            Is.EqualTo(new[] { (6, 1, 2000d), (6, 3, 3000d), (6, 5, 3500d), (6, 4, 4000d) }));
        Assert.That(summary.StarRatingNoteTimings.Select(note => (note.Column, note.StartTime)),
            Is.EqualTo(chart.HitObjects.Select(note => (note.Column, note.StartTime))));
    }

    [Test]
    public void ProjectionKeepsCoincidentStopsAndLastBpmAtTheSamePosition()
    {
        BmsBpmEvent[] bpms = [new(default, 120, 0), new(BmsPosition.FromPulse(4), 180, 2300, 1), new(BmsPosition.FromPulse(4), -240, 2300, 2), new(BmsPosition.FromPulse(16), 150, 6125, 3)];
        BmsStopEvent[] stops = [new(default, 100, 0, 120, 0), new(default, 200, 0, 120, 1), new(BmsPosition.FromPulse(4), 50, 0, 240, 2), new(BmsPosition.FromPulse(4), 75, 0, 240, 3), new(BmsPosition.FromPulse(12), 700, 0, 240, 4)];
        var converter = new BmsTimelineTimeConverter(bpms, stops);
        long[] pulses = [-192, -1, 0, 1, 191, 192, 193, 575, 576, 577, 767, 768, 769, 2000];
        foreach (var pulse in pulses.Concat(pulses.Reverse()))
        {
            var bpm = bpms.LastOrDefault(b => b.Position <= BmsPosition.FromPulse(pulse) / 48);
            if (bpm == default) bpm = bpms[0];
            var stopDuration = stops.Where(s => s.Position >= bpm.Position && s.Position < BmsPosition.FromPulse(pulse) / 48).Sum(s => s.Duration);
            var expected = bpm.Time + (pulse / 48d - bpm.Position.ToDouble()) * (60000 / Math.Abs(bpm.Bpm)) + stopDuration;
            Assert.That(converter.ProjectPositionToTime(BmsPosition.FromPulse(pulse) / 48), Is.EqualTo(expected).Within(1e-10), $"pulse {pulse}");
        }
    }

    [Test]
    public void ProjectionDoesNotSearchStopOriginAgainForEveryNote()
    {
        var bpms = new[] { new BmsBpmEvent(default, 120, 0), new BmsBpmEvent(BmsPosition.FromPulse(250), 180, 150000) };
        var stops = new CountingStops(Enumerable.Range(0, 4096).Select(i => new BmsStopEvent(BmsPosition.FromPulse(i) / 12, 1, 0, 120, i)).ToArray());
        var converter = new BmsTimelineTimeConverter(bpms, stops);
        stops.Reads = 0;
        for (var i = 0; i < 1000; i++)
            converter.ProjectPositionToTime(BmsPosition.FromPulse(i * 13) / 48);
        Assert.That(stops.Reads, Is.LessThanOrEqualTo(14000), "Only the query endpoint needs a STOP lookup; the BPM origin is invariant.");
    }

    [Test]
    public void SortedAndUnsortedTimingInputsKeepCoincidentEventSemantics()
    {
        BmsMeasureInfo[] measures = [new(0, default, BmsPosition.FromPulse(4)), new(1, BmsPosition.FromPulse(4), BmsPosition.FromPulse(4))];
        BmsBpmEvent[] bpms = [new(default, 120, 0), new(BmsPosition.FromPulse(4), 180, 2000, 1), new(BmsPosition.FromPulse(4), -240, 2000, 2), new(BmsPosition.FromPulse(8), 120, 3375, 3)];
        BmsStopEvent[] stops = [new(BmsPosition.FromPulse(4), 125, 0, 240, 0), new(BmsPosition.FromPulse(4), 250, 0, 240, 1)];
        BmsScrollEvent[] scrolls = [new(BmsPosition.FromPulse(4), 0.5, 1), new(BmsPosition.FromPulse(4), 2, 2)];
        BmsSpeedEvent[] speeds = [new(BmsPosition.FromPulse(4), 0.75, 1), new(BmsPosition.FromPulse(4), 1.25, 2)];
        var sorted = BmsTimingMap.FromSortedEvents(measures, bpms, stops, scrolls, speeds, 120);
        var unsorted = new BmsTimingMap(measures.Reverse(), bpms.Reverse(), stops.Reverse(), scrolls.Reverse(), speeds.Reverse(), 120);
        (double Time, double Position, double Scroll, double Speed)[] expected =
        [
            (0, 0, 1, 1), (1999, 1999, 1, 1), (2000, 2000, 1, 1), (2125, 2000, 1, 1),
            (2374, 2000, 1, 1), (2375, 2000, 2, 1.25), (2625, 1000, 2, 1.25),
            (3375, -2000, 2, 1.25), (3625, -1500, 2, 1.25),
        ];
        Assert.That(unsorted.Measures, Is.EqualTo(measures));
        foreach (var map in new[] { sorted, unsorted })
        {
            foreach (var sample in expected.Concat(expected.Reverse()))
            {
                Assert.That(map.GetScrollPositionAtTime(sample.Time), Is.EqualTo(sample.Position).Within(1e-10));
                Assert.That(map.GetScrollFactorAtTime(sample.Time), Is.EqualTo(sample.Scroll));
                Assert.That(map.GetSpeedFactorAtTime(sample.Time), Is.EqualTo(sample.Speed));
            }
            Assert.That(map.ProjectPositionToTime(BmsPosition.FromPulse(4)), Is.EqualTo(2000));
            Assert.That(map.ProjectPositionToTime(BmsPosition.FromPulse(5)), Is.EqualTo(2625));
            Assert.That(map.ProjectPositionToTime(BmsPosition.FromPulse(8)), Is.EqualTo(3375));
        }
    }

    internal static string[] CreateChart(string scenario)
    {
        var lines = new List<string>
        {
            "#TITLE Parser performance", "#ARTIST Fixture", "#BPM 150", "#RANK 2", "#WAV01 tap.wav", "#WAV02 tail.wav",
            "#BPM01 180", "#BPM02 120", "#STOP01 12", "#SCROLL01 0.5", "#SCROLL02 2", "#SPEED01 1.25",
            "#BMP01 background.png", "#TEXT01 text", "#EXRANK01 150",
        };
        var payload = string.Concat(Enumerable.Repeat("01", 16));
        var lnPayload = string.Concat(Enumerable.Repeat("01000200", 4));
        for (var measure = 1; measure <= 320; measure++)
        {
            foreach (var channel in new[] { "11", "12", "13", "14", "15", "18", "19", "16" })
                lines.Add($"#{measure:D3}{channel}:{payload}");
            if (scenario == "timing")
            {
                lines.Add($"#{measure:D3}08:01020102010201020102010201020102");
                lines.Add($"#{measure:D3}09:01000100010001000100010001000100");
                lines.Add($"#{measure:D3}SC:01020000");
                lines.Add($"#{measure:D3}SP:0001");
                lines.Add($"#{measure:D3}01:{payload}");
                lines.Add($"#{measure:D3}04:01");
                lines.Add($"#{measure:D3}99:01");
                lines.Add($"#{measure:D3}A0:01");
            }
            if (scenario == "longnotes")
            {
                lines.Add($"#{measure:D3}51:{lnPayload}");
                lines.Add($"#{measure:D3}52:{lnPayload}");
                lines.Add($"#{measure:D3}D3:00010000");
            }
        }
        return lines.ToArray();
    }

    internal static string Fingerprint(BmsParseResult result) => Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(result)));

    private sealed class CountingStops(BmsStopEvent[] items) : IReadOnlyList<BmsStopEvent>
    {
        public int Reads { get; set; }
        public int Count => items.Length;
        public BmsStopEvent this[int index] { get { Reads++; return items[index]; } }
        public IEnumerator<BmsStopEvent> GetEnumerator() => ((IEnumerable<BmsStopEvent>)items).GetEnumerator();
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
