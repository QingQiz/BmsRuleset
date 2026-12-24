using System.Linq;
using System.Text;
using NUnit.Framework;
using osu.Game.Rulesets.BmsRuleset.Beatmaps;
using osu.Game.Rulesets.BmsRuleset.Beatmaps.Objects;
using osu.Game.Rulesets.BmsRuleset.BmsParser;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Mods;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Mods.Randomisation;

namespace osu.Game.Rulesets.BmsRuleset.Tests.Normal.Mods;

[TestFixture]
public class BmsModNoteRandomTest
{
    private const int total_columns = 8;

    private BmsBeatmap createBeatmap(params (double time, int column)[] notes)
    {
        var beatmap = new BmsBeatmap
        {
            LayoutVariant = BmsLayoutVariant.Bme7K,
        };

        foreach (var (time, col) in notes)
        {
            beatmap.HitObjects.Add(new BmsNote
            {
                StartTime = time,
                Column = col,
            });
        }

        return beatmap;
    }

    /// <summary>
    ///     Creates a simple beatmap with a known pattern for threshold testing.
    /// </summary>
    private BmsBeatmap createPatternBeatmap()
    {
        const double t = 1000;
        // A single column repeated at short intervals → should produce jacks without random.
        // After random, identical-source columns get spread.
        return createBeatmap(
            (t, 1), (t + 30, 1), (t + 60, 1), (t + 90, 1),
            (t + 2000, 3), (t + 2030, 3), (t + 2060, 3), (t + 2090, 3)
        );
    }

    [TestCase(1)]
    [TestCase(42)]
    [TestCase(99)]
    public void TestChordColumnsAreUniqueAndInRange(int seed)
    {
        var beatmap = createBeatmap(
            (1000, 0), (1000, 1), (1000, 2),
            (2000, 3), (2000, 4), (2000, 5)
        );
        var mod = new BmsModNoteRandom { Seed = { Value = seed } };

        mod.ApplyToBeatmap(beatmap);

        foreach (var group in beatmap.HitObjects.GroupBy(note => note.StartTime))
        {
            var columns = group.Select(note => note.Column).ToArray();
            Assert.That(columns, Is.Unique.And.All.InRange(0, total_columns - 1));
        }
    }

    [Test]
    public void TestDifferentSeedDifferentResult()
    {
        var beatmap1 = createBeatmap((1000, 0), (1000, 1), (2000, 2), (2000, 3));
        var beatmap2 = createBeatmap((1000, 0), (1000, 1), (2000, 2), (2000, 3));

        var mod1 = new BmsModNoteRandom { Seed = { Value = 42 } };
        var mod2 = new BmsModNoteRandom { Seed = { Value = 99 } };

        mod1.ApplyToBeatmap(beatmap1);
        mod2.ApplyToBeatmap(beatmap2);

        Assert.That(beatmap1.HitObjects.Select(h => h.Column),
            Is.Not.EqualTo(beatmap2.HitObjects.Select(h => h.Column)));
    }

    [Test]
    public void TestHRandomMode()
    {
        var beatmap = createPatternBeatmap();
        var mod = new BmsModNoteRandom { Mode = { Value = BmsNoteRandomMode.H_Random }, Seed = { Value = 42 } };

        mod.ApplyToBeatmap(beatmap);

        // H_Random should also have shuffled columns.
        Assert.That(beatmap.HitObjects.Select(h => h.Column).Distinct().Count(), Is.GreaterThan(1));
    }

    private static BmsBeatmap decodeBeatmap(string chart)
    {
        var decoded = BmsBeatmapDecoder.DecodeBytes(Encoding.UTF8.GetBytes(chart));
        return (BmsBeatmap)new BmsBeatmapConverter(decoded, new BmsRuleset()).Convert();
    }

    [TestCase(BmsNoteRandomMode.S_Random, false, false)]
    [TestCase(BmsNoteRandomMode.H_Random, true, true)]
    public void TestInvertMineFollowsItsHoldWhenAllColumnsAreOccupied(BmsNoteRandomMode mode, bool includeScratch, bool randomiseLength)
    {
        var beatmap = decodeBeatmap("""
            #BPM 120
            #00011:0101
            #00012:0101
            #00013:0101
            #00014:0101
            #00015:0101
            #00016:0101
            #000D1:000A0000000000000000000000000000
            #00031:00010000000000000000000000000000
            """);
        new BmsModInvert { RandomiseLength = { Value = randomiseLength }, Seed = { Value = 42 } }.ApplyToBeatmap(beatmap);
        var hold = beatmap.HitObjects.OfType<BmsLongNote>().Single(n => n.Column == 1);

        new BmsModNoteRandom { Mode = { Value = mode }, IncludeScratch = { Value = includeScratch }, Seed = { Value = 42 } }.ApplyToBeatmap(beatmap);

        var mine = beatmap.HitObjects.OfType<BmsLandmine>().Single();
        Assert.That(mine.Column, Is.EqualTo(hold.Column));
        Assert.That(mine.LandmineDamagePercent, Is.EqualTo(5));
        Assert.That(beatmap.InvisibleNotes.Single().Column, Is.EqualTo(hold.Column));
        Assert.That(beatmap.HitObjects.Where(n => n.StartTime == 1000).Select(n => n.Column), Is.EquivalentTo(Enumerable.Range(0, 6)));
    }

    [Test]
    public void TestInvertUsesFreeColumnsForNewNotesAndAsManyMinesAsPossible()
    {
        var beatmap = decodeBeatmap("""
            #BPM 120
            #00011:0101
            #00012:0101
            #00013:0101
            #00014:00010100
            #000D1:000A0000
            #000D2:000B0000
            """);
        new BmsModInvert().ApplyToBeatmap(beatmap);
        var held = beatmap.HitObjects.Where(n => n.StartTime == 0).ToArray();
        var head = beatmap.HitObjects.OfType<BmsLongNote>().Single(n => n.StartTime == 500);

        new BmsModNoteRandom { Seed = { Value = 42 } }.ApplyToBeatmap(beatmap);

        var mines = beatmap.HitObjects.OfType<BmsLandmine>().ToArray();
        var occupied = held.Select(n => n.Column).Append(head.Column).ToArray();
        Assert.That(occupied, Is.Unique);
        Assert.That(mines.Select(n => n.Column), Is.Unique.And.Not.Contain(head.Column));
        Assert.That(occupied.Union(mines.Select(n => n.Column)), Is.EquivalentTo(Enumerable.Range(1, 5)));
    }

    [Test]
    public void TestLayeredLongNotesKeepTheirColumnsOccupiedUntilTheLastTail()
    {
        // Two holds start on lane 1. The shorter hold on lane 5 later shares the
        // first hold's target, which must still be blocked at the final chord.
        var beatmap = decodeBeatmap("""
            #BPM 240
            #LNOBJ FF
            #00051:01
            #00151:01
            #00011:000100FF
            #00012:0000000001000001
            #00013:0000000001000001
            #00014:0000000001000001
            #00055:0000000001010000
            #00015:0000000000000001
            """);

        new BmsModNoteRandom { Seed = { Value = 42 } }.ApplyToBeatmap(beatmap);

        var first = beatmap.HitObjects.Single(n => n.StartTime == 0);
        var second = beatmap.HitObjects.Single(n => n.StartTime == 250);
        var chord = beatmap.HitObjects.Where(n => n.StartTime == 500).Select(n => n.Column).ToArray();
        Assert.That(chord, Is.Unique.And.Not.Contain(second.Column));
        Assert.That(chord, Does.Contain(first.Column));
        var finalChord = beatmap.HitObjects.Where(n => n.StartTime == 875).Select(n => n.Column).ToArray();
        Assert.That(finalChord, Is.Unique.And.Not.Contain(first.Column));
    }

    [Test]
    public void TestLongNoteBlocksSubsequentNotesOnSameColumn()
    {
        // An LN at time 1000 on a non-scratch column blocks that column until 1500.
        var beatmap = new BmsBeatmap
        {
            LayoutVariant = BmsLayoutVariant.Bme7K,
        };

        beatmap.HitObjects.Add(new BmsLongNote { StartTime = 1000, Column = 3, Duration = 500 });
        beatmap.HitObjects.Add(new BmsNote { StartTime = 1100, Column = 1 });

        var mod = new BmsModNoteRandom { IncludeScratch = { Value = true }, Seed = { Value = 42 } };
        mod.ApplyToBeatmap(beatmap);

        var lnColumn = beatmap.HitObjects.Single(h => h is BmsLongNote).Column;
        var regularColumn = beatmap.HitObjects.Single(h => h is not BmsLongNote).Column;

        // The regular note at time 1100 (during the LN body) must NOT share the LN's column.
        Assert.That(regularColumn, Is.Not.EqualTo(lnColumn));
    }

    [Test]
    public void TestLongNoteColumnFreedAfterDuration()
    {
        // An LN at time 1000 with duration 200 ends at 1200.
        // A regular note at time 1300 (after LN ends) CAN use the LN's column.
        var beatmap = new BmsBeatmap
        {
            LayoutVariant = BmsLayoutVariant.Bme7K,
        };

        beatmap.HitObjects.Add(new BmsLongNote { StartTime = 1000, Column = 0, Duration = 200 });
        // After the LN ends, add enough notes to force using every column.
        for (var column = 0; column < total_columns; column++)
            beatmap.HitObjects.Add(new BmsNote { StartTime = 1300, Column = column });

        var mod = new BmsModNoteRandom { IncludeScratch = { Value = true }, Seed = { Value = 42 } };
        mod.ApplyToBeatmap(beatmap);

        var lnColumn = beatmap.HitObjects.Single(h => h is BmsLongNote).Column;
        var postLnColumns = beatmap.HitObjects.Where(h => h.StartTime == 1300).Select(h => h.Column).ToArray();

        // With 8 notes at 1300 and 8 columns, the LN's column must be available again.
        Assert.That(postLnColumns, Does.Contain(lnColumn));
    }

    [Test]
    public void TestModAcronym()
    {
        var mod = new BmsModNoteRandom();
        Assert.That(mod.Acronym, Is.EqualTo("NR"));
    }

    [Test]
    public void TestNonScratchNotesNeverLandOnScratchWhenExcluded([Random(1, 100, 10)] int seed)
    {
        // With IncludeScratch=false (default), non-scratch notes must never get column 0.
        var beatmap = createBeatmap(
            (1000, 1), (1000, 2), (1000, 3),
            (2000, 4), (2000, 5), (2000, 6)
        );
        var mod = new BmsModNoteRandom { Seed = { Value = seed } };

        mod.ApplyToBeatmap(beatmap);

        foreach (var note in beatmap.HitObjects)
            Assert.That(note.Column, Is.Not.EqualTo(0), $"Non-scratch note landed on scratch at time {note.StartTime}");
    }

    [Test]
    public void TestSRandomMode()
    {
        var beatmap = createPatternBeatmap();
        var mod = new BmsModNoteRandom { Mode = { Value = BmsNoteRandomMode.S_Random }, Seed = { Value = 42 } };

        mod.ApplyToBeatmap(beatmap);

        // S_Random should have shuffled columns (not all at column 1 anymore).
        Assert.That(beatmap.HitObjects.Select(h => h.Column).Distinct().Count(), Is.GreaterThan(1));
    }

    [Test]
    public void TestScratchColumnWhenIncludeScratchTrue()
    {
        // With IncludeScratch=true, a note on scratch (0) can move to any column.
        var beatmap = createBeatmap((1000, 0), (2000, 1));
        var mod = new BmsModNoteRandom { IncludeScratch = { Value = true }, Seed = { Value = 42 } };

        mod.ApplyToBeatmap(beatmap);

        // At time 1000, the note was at column 0 but can now be at any column.
        var noteAtTime1000 = beatmap.HitObjects.Single(h => h.StartTime == 1000);
        Assert.That(noteAtTime1000.Column, Is.Not.EqualTo(0));
    }

    [Test]
    public void TestScratchIncludedWhenIncludeScratchTrue([Random(1, 100, 10)] int seed)
    {
        // With IncludeScratch=true, column 0 (scratch) must be used by at least one note
        // after shuffling notes across all 8 columns.
        var beatmap = createBeatmap(
            (1000, 0), (1000, 1), (1000, 2), (1000, 3),
            (1000, 4), (1000, 5), (1000, 6), (1000, 7)
        );
        var mod = new BmsModNoteRandom { IncludeScratch = { Value = true }, Seed = { Value = seed } };

        mod.ApplyToBeatmap(beatmap);

        var columns = beatmap.HitObjects.Select(h => h.Column).ToArray();
        Assert.That(columns, Does.Contain(0), "Scratch column should be used when IncludeScratch=true");
    }

    [Test]
    public void TestScratchNotesStayPutWhenIncludeScratchFalse()
    {
        var beatmap = createBeatmap((1000, 0), (1000, 1), (2000, 0), (2000, 3));
        var mod = new BmsModNoteRandom { IncludeScratch = { Value = false }, Seed = { Value = 42 } };

        mod.ApplyToBeatmap(beatmap);

        // Scratch notes (column 0) must stay at column 0.
        var scratchNotes = beatmap.HitObjects.Where(h => h.Column == 0).ToList();
        Assert.That(scratchNotes.Count, Is.EqualTo(2));
    }

    [Test]
    public void TestSeedAutoGeneratedOnApply()
    {
        var mod = new BmsModNoteRandom();
        var beatmap = createBeatmap((1000, 0));

        Assert.That(mod.Seed.Value, Is.Null);
        mod.ApplyToBeatmap(beatmap);
        Assert.That(mod.Seed.Value, Is.Not.Null);
    }

    [Test]
    public void TestSeedDeterminism()
    {
        var beatmap1 = createBeatmap((1000, 0), (1000, 1), (2000, 2), (2000, 3));
        var beatmap2 = createBeatmap((1000, 0), (1000, 1), (2000, 2), (2000, 3));

        var mod1 = new BmsModNoteRandom { Seed = { Value = 42 } };
        var mod2 = new BmsModNoteRandom { Seed = { Value = 42 } };

        mod1.ApplyToBeatmap(beatmap1);
        mod2.ApplyToBeatmap(beatmap2);

        Assert.That(beatmap1.HitObjects.Select(h => (h.StartTime, h.Column)),
            Is.EqualTo(beatmap2.HitObjects.Select(h => (h.StartTime, h.Column))));
    }
}
