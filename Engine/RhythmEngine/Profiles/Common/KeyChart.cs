using System.Collections.Immutable;
using RhythmEngine.Core;

namespace RhythmEngine.Profiles.Common;

/// <summary>The interaction type supplied to key-mode profile compilers, independent of host note classes.</summary>
/// <remarks>Profiles accept only their supported kinds and compile the timing windows, endpoint scoring and recovery policies into note rules.</remarks>
public enum KeyNoteKind
{
    /// <summary>A single press-triggered note with no sustained body.</summary>
    Tap,

    /// <summary>An ordinary hold started by a head press. The profile decides whether its tail requires release and whether endpoint scores are combined.</summary>
    Hold,

    /// <summary>A hold with separate head and tail judgements whose tail requires a release-like action; compiled as CN by the BMS profile.</summary>
    ReleaseHold,

    /// <summary>A hold that also produces sustained gains or losses according to held state during its body; compiled as HCN by the BMS profile.</summary>
    SustainHold,

    /// <summary>A sustained note requiring repeated presses within an allowed interval; holding the control down is insufficient.</summary>
    Roll,

    /// <summary>A single note judged by a release input.</summary>
    Lift,

    /// <summary>A hazard to avoid. Pressing or holding within its configured trigger range causes a penalty, according to the profile's trigger policy.</summary>
    Mine,
}

/// <summary>Source-neutral chart note supplied to a key-mode profile.</summary>
/// <param name="Id">Unique chart-wide note identifier retained by the compiled chart.</param>
/// <param name="Lane">Zero-based lane index.</param>
/// <param name="StartTime">Charted head or single-note time in song-clock microseconds.</param>
/// <param name="EndTime">Charted tail time in song-clock microseconds. Equal to the start time for an instantaneous note.</param>
/// <param name="Kind">Interaction type. Defaults to <see cref="KeyNoteKind.Tap"/>.</param>
/// <param name="Directional">Whether the note uses a lane with distinct directional controls, such as a turntable. Defaults to false.</param>
/// <param name="MineDamage">Damage on a mine hit, in BMS gauge percentage points. Defaults to 10.</param>
public sealed record KeyNote(
    int Id,
    int Lane,
    long StartTime,
    long EndTime,
    KeyNoteKind Kind = KeyNoteKind.Tap,
    bool Directional = false,
    double MineDamage = 10);

/// <param name="Time">Song-clock time in microseconds from which this tempo applies.</param>
/// <param name="BeatsPerMinute">Positive tempo in beats per minute.</param>
public readonly record struct TempoPoint(long Time, double BeatsPerMinute);

/// <param name="StartTime">Start of the chart break in song-clock microseconds.</param>
/// <param name="EndTime">End of the chart break in song-clock microseconds.</param>
public readonly record struct ChartBreak(long StartTime, long EndTime);

/// <summary>Source-neutral input to the key-mode profile compilers. All times are microseconds.</summary>
public sealed class KeyChart
{
    /// <summary>Number of playable lanes, including lanes with no notes.</summary>
    public int LaneCount { get; }

    /// <summary>Notes in source order, which breaks ties for simultaneous notes in the compiled chart.</summary>
    public ImmutableArray<KeyNote> Notes { get; }

    /// <summary>Tempo changes in strictly increasing song time. Omitted tempos default to 120 beats per minute from <see cref="long.MinValue"/>.</summary>
    public ImmutableArray<TempoPoint> Tempos { get; }

    /// <summary>Chronologically ordered, non-overlapping chart breaks. Empty when no breaks are supplied.</summary>
    public ImmutableArray<ChartBreak> Breaks { get; }

    /// <summary>Chart end in song-clock microseconds, at least as late as the latest note end. Defaults to the latest note end or zero for an empty chart.</summary>
    public long EndTime { get; }

    public KeyChart(int laneCount, IEnumerable<KeyNote> notes, IEnumerable<TempoPoint>? tempos = null, IEnumerable<ChartBreak>? breaks = null,
                    long? endTime = null)
    {
        LaneCount = laneCount;
        Notes = [..notes];
        Tempos = [..tempos ?? [new TempoPoint(long.MinValue, 120)]];
        Breaks = [..breaks ?? []];
        var noteEndTime = Notes.Select(note => note.EndTime).DefaultIfEmpty(endTime ?? 0).Max();
        EndTime = Math.Max(noteEndTime, endTime ?? noteEndTime);
        if (laneCount <= 0 || Tempos.IsEmpty || Tempos.Any(t => !double.IsFinite(t.BeatsPerMinute) || t.BeatsPerMinute <= 0)
            || Tempos.Zip(Tempos.Skip(1)).Any(p => p.First.Time >= p.Second.Time)
            || Notes.Any(n => n.StartTime < Tempos[0].Time || !double.IsFinite(n.MineDamage) || n.MineDamage < 0)
            || Breaks.Any(b => b.EndTime < b.StartTime) || Breaks.Zip(Breaks.Skip(1)).Any(b => b.First.EndTime > b.Second.StartTime))
            throw new ArgumentException("A chart requires positive tempos in strict time order covering every note.");
    }

    internal long MoveByBeats(long time, double beats)
    {
        var forward = beats >= 0;
        var remaining = Math.Abs(beats);
        var position = (double)time;
        var index = Tempos.Select((tempo, i) => (tempo, i)).Last(t => t.tempo.Time <= time).i;

        while (remaining > 0)
        {
            var boundary = forward
                ? index + 1 < Tempos.Length ? Tempos[index + 1].Time : double.PositiveInfinity
                : Tempos[index].Time;
            var available = Math.Abs(boundary - position) * Tempos[index].BeatsPerMinute / 60000000;
            if (remaining <= available || (!forward && index == 0))
                return checked((long)Math.Round(position + (forward ? 1 : -1) * remaining * 60000000 / Tempos[index].BeatsPerMinute));

            remaining -= available;
            position = boundary;
            index += forward ? 1 : -1;
        }

        return time;
    }

    internal Chart Compile(Func<KeyNote, INoteRule> createRule, Func<KeyNote, ImmutableArray<ScoringOpportunity>> createScoringOpportunities,
                           IEnumerable<ComboTicks>? comboTicks = null)
    {
        var notes = ImmutableArray.CreateRange(Notes, static (note, create) =>
            new ChartNote(note.Id, note.Lane, note.StartTime, note.EndTime, create(note)), createRule);
        return new Chart(LaneCount, notes, ScoringOpportunities(createScoringOpportunities), comboTicks);
    }

    internal ImmutableArray<ScoringOpportunity> ScoringOpportunities(Func<KeyNote, ImmutableArray<ScoringOpportunity>> create)
    {
        // Most notes contribute one part. Keep the small per-note arrays unboxed when flattening them.
        var opportunities = ImmutableArray.CreateBuilder<ScoringOpportunity>(Notes.Length);
        foreach (var note in Notes)
            opportunities.AddRange(create(note));
        return opportunities.DrainToImmutable();
    }
}
