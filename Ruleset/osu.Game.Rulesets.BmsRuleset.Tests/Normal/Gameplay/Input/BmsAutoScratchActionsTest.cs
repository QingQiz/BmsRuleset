using System;
using System.Linq;
using System.Collections.Generic;
using NUnit.Framework;
using osu.Game.Rulesets.BmsRuleset.Beatmaps;
using osu.Game.Rulesets.BmsRuleset.Beatmaps.Objects;
using osu.Game.Rulesets.BmsRuleset.BmsParser;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Configuration;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Mods;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement;
using osu.Game.Rulesets.BmsRuleset.IO.Input;

namespace osu.Game.Rulesets.BmsRuleset.Tests.Normal.Gameplay.Input;

[TestFixture]
public class BmsAutoScratchActionsTest
{
    [Test]
    public void TapIsProducedOnceAtItsDeadline()
    {
        var producer = create([new BmsNote { StartTime = 1000, Column = 0 }]);
        Assert.That(drain(producer, 999), Is.Empty);
        Assert.That(drain(producer, 1000), Is.EqualTo(new[] { new ActionChange(BmsAction.Scratch, true) }));
        Assert.That(drain(producer, 1000), Is.Empty);
        Assert.That(drain(producer, 1010), Is.EqualTo(new[] { new ActionChange(BmsAction.Scratch, false) }));
    }

    [TestCase(BmsLongNoteMode.LongNote)]
    [TestCase(BmsLongNoteMode.ChargeNote)]
    [TestCase(BmsLongNoteMode.HellChargeNote)]
    public void LongNoteTailUsesOrdinaryReleaseAndReversal(BmsLongNoteMode mode)
    {
        var producer = create([new BmsLongNote { StartTime = 1000, Duration = 500, Column = 0 }], mode);
        Assert.That(drain(producer, 1000), Is.EqualTo(new[] { new ActionChange(BmsAction.Scratch, true) }));
        Assert.That(drain(producer, 1499), Is.Empty);
        Assert.That(drain(producer, 1500), Is.EqualTo(mode == BmsLongNoteMode.LongNote
            ? new[] { new ActionChange(BmsAction.Scratch, false) }
            : [new ActionChange(BmsAction.Scratch, false), new ActionChange(BmsAction.ScratchReverse, true)]));
        Assert.That(drain(producer, 1510), Is.EqualTo(mode == BmsLongNoteMode.LongNote
            ? Array.Empty<ActionChange>() : [new ActionChange(BmsAction.ScratchReverse, false)]));
    }

    [Test]
    public void CrossedShortNotesRetainEveryTransition()
    {
        var producer = create([
            new BmsLongNote { StartTime = 1000, Duration = .0001, Column = 0 },
            new BmsLongNote { StartTime = 1000.0002, Duration = .0001, Column = 0 },
        ], BmsLongNoteMode.ChargeNote);
        Assert.That(drain(producer, 1001), Is.EqualTo(new[]
        {
            new ActionChange(BmsAction.Scratch, true), new ActionChange(BmsAction.Scratch, false),
            new ActionChange(BmsAction.ScratchReverse, true), new ActionChange(BmsAction.ScratchReverse, false),
            new ActionChange(BmsAction.Scratch, true), new ActionChange(BmsAction.Scratch, false),
            new ActionChange(BmsAction.ScratchReverse, true),
        }));
    }

    [Test]
    public void RewindRestoresHeldStateAndRearmsDeadlines()
    {
        var producer = create([new BmsLongNote { StartTime = 1000, Duration = 500, Column = 0 }], BmsLongNoteMode.ChargeNote);
        drain(producer, 1600);
        Assert.That(drain(producer, 1505), Is.EqualTo(new[] { new ActionChange(BmsAction.ScratchReverse, true) }));
        Assert.That(drain(producer, 1200), Is.EqualTo(new[]
        {
            new ActionChange(BmsAction.ScratchReverse, false), new ActionChange(BmsAction.Scratch, true),
        }));
        Assert.That(drain(producer, 999), Is.EqualTo(new[] { new ActionChange(BmsAction.Scratch, false) }));
        Assert.That(drain(producer, 1000), Is.EqualTo(new[] { new ActionChange(BmsAction.Scratch, true) }));
    }

    [Test]
    public void AdjacentHoldsReleaseBeforePressingAgainAtTheSameTime()
    {
        var producer = create([
            new BmsLongNote { StartTime = 1000, Duration = 100, Column = 0 },
            new BmsLongNote { StartTime = 1100, Duration = 100, Column = 0 },
        ]);
        drain(producer, 1000);
        Assert.That(drain(producer, 1100), Is.EqualTo(new[]
        {
            new ActionChange(BmsAction.Scratch, false), new ActionChange(BmsAction.Scratch, true),
        }));
        Assert.That(drain(producer, 1100), Is.Empty);
        Assert.That(drain(producer, 1200), Is.EqualTo(new[] { new ActionChange(BmsAction.Scratch, false) }));
    }

    [Test]
    public void BothScratchColumnsCanRemainHeldIndependently()
    {
        var producer = create([
            new BmsLongNote { StartTime = 1000, Duration = 200, Column = 0 },
            new BmsLongNote { StartTime = 1000, Duration = 400, Column = 15 },
        ], layout: BmsLayoutVariant.Bme7KDouble);
        Assert.That(drain(producer, 1000), Is.EqualTo(new[]
        {
            new ActionChange(BmsAction.Scratch, true), new ActionChange(BmsAction.P2Scratch, true),
        }));
        Assert.That(drain(producer, 1200), Is.EqualTo(new[] { new ActionChange(BmsAction.Scratch, false) }));
        Assert.That(drain(producer, 1400), Is.EqualTo(new[] { new ActionChange(BmsAction.P2Scratch, false) }));
    }

    [TestCase(BmsLayoutVariant.Bme7KDouble, 15, BmsAction.P2Scratch)]
    [TestCase(BmsLayoutVariant.Bme7K2P, 0, BmsAction.Scratch)]
    [TestCase(BmsLayoutVariant.Bms5KDouble, 11, BmsAction.P2Scratch)]
    [TestCase(BmsLayoutVariant.Keyboard24K, 24, BmsAction.KeyboardKey25)]
    [TestCase(BmsLayoutVariant.Keyboard24K, 25, BmsAction.KeyboardKey26)]
    [TestCase(BmsLayoutVariant.Keyboard24KDouble, 50, BmsAction.KeyboardKey51)]
    [TestCase(BmsLayoutVariant.Keyboard24KDouble, 51, BmsAction.KeyboardKey52)]
    public void OnlyScratchColumnsProduceActions(BmsLayoutVariant layout, int column, BmsAction expected)
    {
        var producer = create([
            new BmsNote { StartTime = 1000, Column = column },
            new BmsNote { StartTime = 1000, Column = 1 },
            new BmsLandmine { StartTime = 1200, Column = column },
        ], layout: layout);
        var input = (IBmsActionProducer)producer.Mod;
        Assert.That(input.AllowPhysicalAction(expected), Is.False);
        Assert.That(input.AllowPhysicalAction(BmsKeyBindingConfiguration.ActionForColumn(layout, 1)!.Value), Is.True);
        Assert.That(drain(producer, 1000), Is.EqualTo(new[] { new ActionChange(expected, true) }));
        Assert.That(drain(producer, 2000), Is.EqualTo(new[] { new ActionChange(expected, false) }));
    }

    [TestCase(26)]
    [TestCase(52)]
    [TestCase(64)]
    public void GenericKeyboardKeepsPhysicalPitchBendKeys(int keys)
    {
        var columns = new[] { 24, 25, 50, 51 }.Where(column => column < keys).ToArray();
        var producer = create([.. columns.Select(column => new BmsNote { StartTime = 1000, Column = column })],
            layout: BmsLayout.GenericLayout(keys));
        var input = (IBmsActionProducer)producer.Mod;
        Assert.That(columns.All(column => input.AllowPhysicalAction(BmsAction.KeyboardKey1 + column)), Is.True);
        Assert.That(drain(producer, 2000), Is.Empty);
    }

    [TestCase(BmsLayoutVariant.Popn9K)]
    [TestCase(BmsLayoutVariant.Popn9K2P)]
    [TestCase(BmsLayoutVariant.Popn9KDouble)]
    public void LayoutWithoutScratchProducesNoActions(BmsLayoutVariant layout)
    {
        var producer = create([new BmsNote { StartTime = 1000, Column = 0 }], layout: layout);
        Assert.That(drain(producer, 2000), Is.Empty);
    }

    [Test]
    public void PollingAndRewindingDoNotAllocate()
    {
        var producer = create([new BmsNote { StartTime = 1000, Column = 0 }]);
        // Warm both paths so the assertion isolates the mod's steady-state allocation cost.
        for (var i = 0; i < 2; i++)
        {
            drain(producer, 1010);
            drain(producer, 0);
        }
        var before = GC.GetAllocatedBytesForCurrentThread();
        drain(producer, 1010);
        drain(producer, 0);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.That(allocated, Is.Zero);
    }

    private static ActionRecorder create(List<BmsHitObject> notes, BmsLongNoteMode mode = BmsLongNoteMode.LongNote,
                                             BmsLayoutVariant layout = BmsLayoutVariant.Bme7K)
    {
        var mod = new BmsModAutoScratch();
        var recorder = new ActionRecorder(mod);
        var beatmap = new BmsBeatmap { LayoutVariant = layout, LockedLongNoteMode = mode };
        foreach (var note in notes.OfType<BmsLongNote>())
            note.Kind = mode.ToNoteKind();
        foreach (var note in notes)
        {
            note.Beatmap = beatmap;
            beatmap.HitObjects.Add(note);
        }
        mod.PrepareActions(beatmap, new BmsEngineChart(beatmap),
            action => recorder.Changes.Add(new ActionChange(action, true)),
            action => recorder.Changes.Add(new ActionChange(action, false)));
        return recorder;
    }

    private static List<ActionChange> drain(ActionRecorder recorder, double time)
    {
        recorder.Changes.Clear();
        recorder.Mod.UpdateActions(time);
        return recorder.Changes;
    }
    private readonly record struct ActionChange(BmsAction Action, bool Pressed);

    private sealed record ActionRecorder(BmsModAutoScratch Mod)
    {
        public List<ActionChange> Changes { get; } = [];
    }
}
