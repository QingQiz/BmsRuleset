using System.IO;
using System.Linq;
using NUnit.Framework;
using RhythmEngine.Profiles.Bms;
using osu.Game.Audio;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Beatmaps.Timing;
using osu.Game.Rulesets.BmsRuleset.Beatmaps;
using osu.Game.Rulesets.BmsRuleset.Beatmaps.Objects;
using osu.Game.Rulesets.BmsRuleset.BmsParser;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Objects.Types;

namespace osu.Game.Rulesets.BmsRuleset.Tests.Normal.BeatmapTest.Conversion;

[TestFixture]
public class BmsBeatmapConversionTest
{
    [Test]
    public void TestAllowsSupportedForeignConversionForBms()
    {
        var mania = createManiaBeatmap(7).BeatmapInfo;
        var bms = new RulesetInfo { ShortName = Constant.SHORT_NAME, OnlineID = -1 };

        Assert.That(BmsBeatmapConverter.AllowsGameplay(mania, bms, true), Is.True);
    }

    [Test]
    public void TestRejectsForeignConversionWhenDisabled()
    {
        var mania = createManiaBeatmap(7).BeatmapInfo;
        var bms = new RulesetInfo { ShortName = Constant.SHORT_NAME, OnlineID = -1 };

        Assert.That(BmsBeatmapConverter.AllowsGameplay(mania, bms, false), Is.False);
    }

    [Test]
    public void TestDoesNotExtendForeignConversionToOtherTargetRulesets()
    {
        var mania = createManiaBeatmap(7).BeatmapInfo;
        var catchRuleset = new RulesetInfo { ShortName = "fruits", OnlineID = 2 };

        Assert.That(BmsBeatmapConverter.AllowsGameplay(mania, catchRuleset, true), Is.False);
    }

    [TestCase(1)]
    [TestCase(4)]
    [TestCase(6)]
    [TestCase(8)]
    [TestCase(9)]
    public void TestBeatmapConverterRejectsNon7KMania(int keyCount)
    {
        var converter = new BmsRuleset().CreateBeatmapConverter(createManiaBeatmap(keyCount, new TestManiaNote()));

        Assert.That(converter.CanConvert(), Is.False);
    }

    private static Beatmap createManiaBeatmap(int keyCount, params HitObject[] hitObjects)
    {
        var difficulty = new BeatmapDifficulty { CircleSize = keyCount };

        return new Beatmap
        {
            BeatmapInfo = new BeatmapInfo(
                new RulesetInfo { OnlineID = 3, ShortName = "mania" },
                difficulty),
            HitObjects = [.. hitObjects],
        };
    }

    private class TestManiaNote : HitObject, IHasColumn, IHasXPosition
    {
        public int Column { get; init; }

        public float X { get; set; }
    }

    private sealed class TestManiaHold : TestManiaNote, IHasDuration
    {
        public double EndTime => StartTime + Duration;

        public double Duration { get; set; }
    }

    private sealed class TestLegacyManiaNote : HitObject, IHasXPosition
    {
        public float X { get; set; }
    }

    [Test]
    public void TestBeatmapConverterCanConvert7KMania()
    {
        var converter = new BmsRuleset().CreateBeatmapConverter(createManiaBeatmap(7, new TestManiaNote()));

        Assert.That(converter.CanConvert(), Is.True);
    }

    [Test]
    public void TestBeatmapConverterRejectsBmsObjectsWithoutNativeBeatmapData()
    {
        var beatmap = new Beatmap
        {
            HitObjects =
            {
                new BmsHitObject { StartTime = 1000, Column = 0 },
                new BmsLongNote { StartTime = 2000, Column = 1, Duration = 500 },
            },
        };
        var converter = new BmsRuleset().CreateBeatmapConverter(beatmap);

        Assert.That(converter.CanConvert(), Is.False);
        Assert.Throws<InvalidDataException>(() => converter.Convert());
    }

    [Test]
    public void TestEmptyFrameworkPlaceholderStillConverts()
    {
        var converter = new BmsRuleset().CreateBeatmapConverter(new Beatmap());

        Assert.That(converter.CanConvert(), Is.False);
        var converted = (BmsBeatmap)converter.Convert();
        Assert.That(converted.HitObjects, Is.Empty);
        Assert.That(converted.TotalColumns, Is.EqualTo(BmsLayout.BMS5_KEY_COLUMNS));
        Assert.That(converted.TimingMap, Is.Not.Null);
    }

    [Test]
    public void TestBeatmapConverterConvert()
    {
        var beatmap = new BmsBeatmap
        {
            TotalColumns = BmsLayout.BMS5_KEY_COLUMNS,
            TimingMap = BmsChartParser.Parse([]).TimingMap,
            HitObjects =
            {
                new BmsHitObject { StartTime = 1000, Column = 2 },
                new BmsLongNote { StartTime = 2000, Column = 5, Duration = 800 },
            },
        };
        var converter = new BmsRuleset().CreateBeatmapConverter(beatmap);
        var converted = converter.Convert();

        Assert.That(converted.HitObjects.Count, Is.EqualTo(2));
    }

    [Test]
    public void TestBeatmapConverterRejects7KFromOtherRuleset()
    {
        var beatmap = createManiaBeatmap(7, new TestManiaNote());
        beatmap.BeatmapInfo.Ruleset = new RulesetInfo { OnlineID = 0, ShortName = "osu" };

        var converter = new BmsRuleset().CreateBeatmapConverter(beatmap);

        Assert.That(converter.CanConvert(), Is.False);
    }

    [Test]
    public void TestBeatmapConverterRejectsForeignHitObjects()
    {
        var beatmap = new Beatmap
        {
            HitObjects =
            {
                new HitObject { StartTime = 1000 },
            },
        };
        var converter = new BmsRuleset().CreateBeatmapConverter(beatmap);

        Assert.That(converter.CanConvert(), Is.False);
    }

    [Test]
    public void TestConvert7KManiaColumnsAndHoldNote()
    {
        var hitObjects = Enumerable.Range(0, 7)
            .Select(column => (HitObject)new TestManiaNote
            {
                StartTime = 1000 + column * 100,
                Column = column,
                X = column * (512f / 7) + 1,
            })
            .ToList();
        hitObjects.Add(new TestManiaHold
        {
            StartTime = 2000,
            Duration = 750,
            Column = 3,
            X = 3 * (512f / 7) + 1,
            Samples = [new HitSampleInfo(HitSampleInfo.HIT_NORMAL)],
        });

        var converter = new BmsRuleset().CreateBeatmapConverter(createManiaBeatmap(7, [.. hitObjects]));
        var converted = (BmsBeatmap)converter.Convert();

        Assert.Multiple(() =>
        {
            Assert.That(converted.TotalColumns, Is.EqualTo(BmsLayout.BME7_KEY_COLUMNS));
            Assert.That(converted.LayoutVariant, Is.EqualTo(BmsLayoutVariant.Bme7K));
            Assert.That(converted.Difficulty.CircleSize, Is.EqualTo(BmsLayout.BME7_KEY_COLUMNS));
            Assert.That(converted.BeatmapInfo.Difficulty.CircleSize, Is.EqualTo(7));
            Assert.That(converted.Rank, Is.EqualTo(2));
            Assert.That(converted.Total, Is.EqualTo(BmsGaugeCalculator.CalculateDefaultTotal(hitObjects.Count)).Within(0.000001));
            Assert.That(converted.Difficulty.OverallDifficulty, Is.EqualTo(2));
            Assert.That(converted.Difficulty.ApproachRate, Is.EqualTo(converted.Total).Within(0.000001));
            Assert.That(converted.LockedLongNoteMode, Is.EqualTo(BmsLongNoteMode.ChargeNote));
            Assert.That(converted.Difficulty.DrainRate, Is.EqualTo(2));
            Assert.That(converted.BeatmapInfo.Difficulty.DrainRate, Is.EqualTo(5));
            Assert.That(converted.HitObjects.Take(7).Select(h => h.Column), Is.EqualTo(Enumerable.Range(1, 7)));
            Assert.That(converted.HitObjects, Has.None.Matches<BmsHitObject>(h => h.Column == 0));

            var hold = converted.HitObjects.OfType<BmsLongNote>().Single();
            Assert.That(hold.Column, Is.EqualTo(4));
            Assert.That(hold.StartTime, Is.EqualTo(2000));
            Assert.That(hold.Duration, Is.EqualTo(750));
            Assert.That(hold.Samples, Has.Count.EqualTo(1));
        });
    }

    [Test]
    public void TestConvertLegacyManiaXPositionToBmsColumn()
    {
        var beatmap = createManiaBeatmap(7,
            new TestLegacyManiaNote { X = 0 },
            new TestLegacyManiaNote { X = 511 });

        var converted = (BmsBeatmap)new BmsRuleset().CreateBeatmapConverter(beatmap).Convert();

        Assert.That(converted.HitObjects.Select(h => h.Column), Is.EqualTo([1, 7]));
    }

    [Test]
    public void TestConvertManiaBpmAndScrollSpeed()
    {
        var beatmap = createManiaBeatmap(7,
            new TestManiaNote { StartTime = 0 },
            new TestManiaNote { StartTime = 4000 });
        beatmap.ControlPointInfo.Add(0, new TimingControlPoint { BeatLength = 500 });
        beatmap.ControlPointInfo.Add(2000, new TimingControlPoint { BeatLength = 250 });
        beatmap.ControlPointInfo.Add(3000, new EffectControlPoint { ScrollSpeed = 0.5 });

        var converted = (BmsBeatmap)new BmsRuleset().CreateBeatmapConverter(beatmap).Convert();
        var timingMap = converted.TimingMap!;

        Assert.Multiple(() =>
        {
            Assert.That(timingMap.ScrollReferenceBpm, Is.EqualTo(120).Within(0.000001));
            Assert.That(timingMap.BpmEvents.Select(e => (e.Position.ToDouble(), e.Bpm)), Is.EqualTo(
            [
                (0L, 120d),
                (4d, 240d),
            ]));
            Assert.That(timingMap.ProjectPositionToTime(BmsPosition.FromPulse(4)), Is.EqualTo(2000).Within(0.000001));
            Assert.That(timingMap.GetScrollPositionAtTime(2000), Is.EqualTo(2000).Within(0.000001));
            Assert.That(timingMap.GetScrollPositionAtTime(3000), Is.EqualTo(4000).Within(0.000001));
            Assert.That(timingMap.GetScrollPositionAtTime(3500), Is.EqualTo(4500).Within(0.000001));
            Assert.That(timingMap.GetScrollFactorAtTime(3500), Is.EqualTo(0.5).Within(0.000001));
        });
    }

    [Test]
    public void FractionalManiaTimingKeepsAuthoredTimesAcrossBpmChanges()
    {
        var source = createManiaBeatmap(7, new TestManiaNote { StartTime = 17.5 },
            new TestManiaHold { StartTime = 2123.375, Duration = 1000.25 });
        double[] bpms = [137, 149, 167, 131];
        for (var i = 0; i < bpms.Length; i++)
            source.ControlPointInfo.Add(1000 * i, new TimingControlPoint { BeatLength = 60000 / bpms[i] });
        source.ControlPointInfo.Add(2200.625, new EffectControlPoint { ScrollSpeed = 0.5 });

        var converted = (BmsBeatmap)new BmsBeatmapConverter(source, new BmsRuleset()).Convert();
        var map = converted.TimingMap!;
        Assert.That(converted.HitObjects.Select(note => note.StartTime), Is.EqualTo(new[] { 17.5, 2123.375 }));
        Assert.That(converted.HitObjects.OfType<BmsLongNote>().Single().EndTime, Is.EqualTo(3123.625));
        Assert.That(map.BpmEvents.Select(point => point.Time), Is.EqualTo(new double[] { 0, 1000, 2000, 3000 }));
        Assert.That(map.ProjectPositionToTime(map.ScrollEvents.Last().Position), Is.EqualTo(2200.625).Within(1e-7));
    }

    [Test]
    public void TestConvertManiaMeasureAlignmentBeforeZero()
    {
        var beatmap = createManiaBeatmap(7,
            new TestManiaNote { StartTime = 0 },
            new TestManiaNote { StartTime = 5000 });
        beatmap.ControlPointInfo.Add(-500, new TimingControlPoint
        {
            BeatLength = 500,
            TimeSignature = TimeSignature.SimpleQuadruple,
        });

        var converted = (BmsBeatmap)new BmsRuleset().CreateBeatmapConverter(beatmap).Convert();
        var timingMap = converted.TimingMap!;
        var firstBoundary = BmsPosition.FromPulse(3);

        Assert.Multiple(() =>
        {
            Assert.That(timingMap.Measures[0].CoordinateSpan, Is.EqualTo(firstBoundary));
            Assert.That(timingMap.Measures[1].StartPosition, Is.EqualTo(firstBoundary));
            Assert.That(timingMap.ProjectPositionToTime(firstBoundary), Is.EqualTo(1500).Within(0.000001));
        });
    }

    [Test]
    public void TestConvertManiaOffGridScrollSpeedTiming()
    {
        var beatmap = createManiaBeatmap(7,
            new TestManiaNote { StartTime = 0 },
            new TestManiaNote { StartTime = 3000 });
        beatmap.ControlPointInfo.Add(0, new TimingControlPoint { BeatLength = 500 });
        beatmap.ControlPointInfo.Add(1234.5, new EffectControlPoint { ScrollSpeed = 2 });

        var converted = (BmsBeatmap)new BmsRuleset().CreateBeatmapConverter(beatmap).Convert();
        var timingMap = converted.TimingMap!;

        Assert.That(timingMap.GetScrollPositionAtTime(2234.5), Is.EqualTo(3234.5).Within(0.01));
    }

    [Test]
    public void TestConvertManiaTimeSignatureResetsMeasureAtTimingPoint()
    {
        var beatmap = createManiaBeatmap(7,
            new TestManiaNote { StartTime = 0 },
            new TestManiaNote { StartTime = 5000 });
        beatmap.ControlPointInfo.Add(0, new TimingControlPoint
        {
            BeatLength = 500,
            TimeSignature = TimeSignature.SimpleQuadruple,
        });
        beatmap.ControlPointInfo.Add(1500, new TimingControlPoint
        {
            BeatLength = 500,
            TimeSignature = TimeSignature.SimpleTriple,
        });

        var converted = (BmsBeatmap)new BmsRuleset().CreateBeatmapConverter(beatmap).Convert();
        var measures = converted.TimingMap!.Measures;
        var threeQuarterMeasure = BmsPosition.FromPulse(3);

        Assert.Multiple(() =>
        {
            Assert.That(measures[0].StartPosition, Is.EqualTo(default(BmsPosition)));
            Assert.That(measures[0].CoordinateSpan, Is.EqualTo(threeQuarterMeasure));
            Assert.That(measures[1].StartPosition, Is.EqualTo(threeQuarterMeasure));
            Assert.That(measures[1].CoordinateSpan, Is.EqualTo(threeQuarterMeasure));
        });
    }

    [Test]
    public void TestMissingNativeTimingMapIsRejected()
    {
        var longNote = new BmsLongNote
        {
            StartTime = 120000,
            Duration = 5000,
            Column = 1,
        };
        var beatmap = new BmsBeatmap
        {
            TotalColumns = 8,
            LayoutVariant = BmsLayoutVariant.Bme7K,
            HitObjects = { longNote },
        };

        Assert.Throws<InvalidDataException>(() => new BmsRuleset().CreateBeatmapConverter(beatmap).Convert());
    }

    [Test]
    public void TestMissingNativeLayoutIsRejected()
    {
        var beatmap = new BmsBeatmap
        {
            TimingMap = BmsChartParser.Parse([]).TimingMap,
            HitObjects = { new BmsNote { Column = 7 } },
        };

        Assert.Throws<InvalidDataException>(() => new BmsRuleset().CreateBeatmapConverter(beatmap).Convert());
    }

    [Test]
    public void TestJudgementContextStampedOnHitObject()
    {
        var beatmap = new BmsBeatmap
        {
            LayoutVariant = BmsLayoutVariant.Bme7K,
            TotalColumns = 8,
            Rank = 1,
            TimingMap = BmsChartParser.Parse([]).TimingMap,
            HitObjects =
            {
                new BmsHitObject { StartTime = 1000, Column = 1 },
            },
        };
        var converter = new BmsRuleset().CreateBeatmapConverter(beatmap);
        var converted = (BmsBeatmap)converter.Convert();

        Assert.That(converted.HitObjects[0].Beatmap.Rank, Is.EqualTo(1));
        Assert.That(converted.HitObjects[0].Beatmap.LayoutVariant, Is.EqualTo(BmsLayoutVariant.Bme7K));
    }
}
