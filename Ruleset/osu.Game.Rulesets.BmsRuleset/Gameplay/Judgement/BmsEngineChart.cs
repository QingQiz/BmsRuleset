using System;
using System.Collections.Generic;
using System.Linq;
using RhythmEngine.Core;
using RhythmEngine.Profiles.Common;
using osu.Game.Rulesets.BmsRuleset.Beatmaps;
using osu.Game.Rulesets.BmsRuleset.Beatmaps.Objects;
using osu.Game.Rulesets.BmsRuleset.BmsParser;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement.Profiles;

namespace osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement;

/// <summary>Freezes imported chart and mod values into the standalone engine's contracts.</summary>
internal sealed class BmsEngineChart
{
    /// <summary>Logical layout at compilation, before any visual reordering of columns.</summary>
    internal BmsLayoutVariant Layout { get; }

    /// <summary>Host objects in the chart's judgement order. Each index is the engine note ID.</summary>
    internal BmsHitObject[] Objects { get; }

    /// <summary>Non-playable sample sources with IDs following the final playable object.</summary>
    private readonly BmsInvisibleNote[] extraKeySoundSources;

    /// <summary>Immutable rules, provenance and optional presentation capabilities of the selected preset.</summary>
    internal CompiledProfile Rules { get; }

    /// <summary>Engine ID for each host object belonging to this conversion.</summary>
    internal IReadOnlyDictionary<BmsHitObject, int> Ids { get; }

    /// <summary>Immutable engine notes and scoring plan in judgement order.</summary>
    internal Chart Chart => Rules.Chart;

    /// <summary>Host rules and presentation selected by the applied mods.</summary>
    internal GameplayProfile Profile { get; }

    /// <summary>Base session rules before per-attempt input and gauge settings are applied.</summary>
    internal SessionConfiguration Configuration => Rules.Configuration;

    /// <summary>Maximum chart score in the selected profile's scoring units.</summary>
    internal double MaximumScore { get; }

    /// <summary>First possible input in host milliseconds, or zero for an empty chart.</summary>
    internal double EarliestInputTime => Objects.Select(note => note.StartTime + TimingFor(note).EarliestInputOffset / 1000.0).DefaultIfEmpty(0).Min();

    internal BmsEngineChart(BmsBeatmap beatmap, GameplayProfile? profile = null)
    {
        Layout = beatmap.LayoutVariant;
        var columnCount = beatmap.TotalColumns;
        var scratch = Layout switch
        {
            BmsLayoutVariant.Bms5K or BmsLayoutVariant.Bms5K2P or BmsLayoutVariant.Bms5KDouble => 5,
            BmsLayoutVariant.Bme7K or BmsLayoutVariant.Bme7K2P or BmsLayoutVariant.Bme7KDouble => 7,
            _ => -1,
        };
        var notesByColumn = beatmap.HitObjects.Where(n => n is not BmsInvisibleNote).ToLookup(n => n.Column);
        // The host's chart traversal order is observable when simultaneous results clip a gauge.
        Objects = Enumerable.Range(0, columnCount).OrderBy(column => scratch < 0 || column > scratch ? column : column == 0 ? scratch : column - 1)
            .SelectMany(column => notesByColumn[column].OrderBy(n => n.StartTime)).ToArray();
        Ids = Objects.Select((note, id) => (note, id)).ToDictionary(pair => pair.note, pair => pair.id);
        Profile = profile ?? BmsGameplayProfile.INSTANCE;
        BmsInvisibleNote[] extraSources = [];
        Rules = Profile.Compile(Objects, new KeyChart(columnCount, Objects.Select(createKeyNote),
            endTime: beatmap.PracticeEndTime is { } practiceEndTime ? Time.FromMilliseconds(practiceEndTime) : null), beatmap, collectMarkers);
        extraKeySoundSources = extraSources;
        MaximumScore = Configuration.Score.MaximumScore(Chart.ScorePlan);

        IEnumerable<KeySoundMarker> collectMarkers()
        {
            extraSources = [.. beatmap.InvisibleNotes, .. beatmap.PracticeInitialKeySounds];
            return extraSources.Select((note, i) => (Note: note, Id: Objects.Length + i))
                .OrderBy(entry => entry.Note.StartTime)
                .Select(entry => new KeySoundMarker(entry.Id, entry.Note.Column, Time.FromMilliseconds(entry.Note.StartTime)));
        }
    }

    internal BmsHitObject KeySoundSource(int id) => id < Objects.Length ? Objects[id] : extraKeySoundSources[id - Objects.Length];

    internal NoteTiming TimingFor(BmsHitObject note)
        => Chart.Notes[Ids[note]].Rule is INoteTiming timed
            ? timed.Timing
            : throw new NotSupportedException($"{Rules.Descriptor.Id} does not expose static timing for {KindFor(note)}.");

    internal HoldPresentation PresentHold(BmsLongNote note, NoteSnapshot snapshot, double time, bool held)
    {
        var present = Rules.HoldPresentation ?? throw new NotSupportedException($"{Rules.Descriptor.Id} does not support hold presentation.");
        return present(note.Kind, snapshot, new HoldPresentationContext(time, note.StartTime, note.EndTime, held, TimingFor(note).TailDeadline));
    }

    internal static KeyNoteKind KindFor(BmsHitObject note) => note switch
    {
        BmsLandmine => KeyNoteKind.Mine,
        BmsLongNote hold => hold.Kind,
        _ => KeyNoteKind.Tap,
    };

    private KeyNote createKeyNote(BmsHitObject note, int id)
    {
        var longNote = note as BmsLongNote;
        var kind = KindFor(note);
        var start = Time.FromMilliseconds(note.StartTime);
        var end = longNote == null ? start : Time.FromMilliseconds(longNote.EndTime);
        (start, end) = Profile.EngineNoteTimes(kind, start, end);
        return new KeyNote(id, note.Column, start, end, kind,
            Directional: BmsLayout.IsScratchColumn(note.Column, Layout)
                         && Layout is not (BmsLayoutVariant.Keyboard24K or BmsLayoutVariant.Keyboard24KDouble),
            MineDamage: note is BmsLandmine mine ? mine.LandmineDamagePercent : 0);
    }
}
