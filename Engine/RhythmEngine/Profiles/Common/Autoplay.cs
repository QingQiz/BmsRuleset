using RhythmEngine.Core;
using RhythmEngine.Profiles.Patterns;

namespace RhythmEngine.Profiles.Common;

internal static class Autoplay
{
    internal static IEnumerable<AutoplayInput> PlanInSourceOrder(Chart chart, IEnumerable<AutoplayNoteTime> source, Func<INoteRule, INoteRule> unwrap)
        => ordered(planInSourceOrder(chart, source, unwrap));

    private static IEnumerable<AutoplayInput> planInSourceOrder(Chart chart, IEnumerable<AutoplayNoteTime> source, Func<INoteRule, INoteRule> unwrap)
    {
        // Compilation can reorder notes or quantise them. Same-time edges use the imported order and precision here.
        var notes = source.Select(entry => (Time: entry, Note: chart.Notes[chart.NoteIndices[entry.NoteId]])).ToArray();
        for (var i = 0; i < notes.Length; i++)
        {
            var (time, note) = notes[i];
            var rule = unwrap(note.Rule);
            if (rule is MineRule)
                continue;

            if (rule is not (TapRule { Configuration.OnRelease: false } or HoldRule { Configuration.RequiresRetrigger: false }))
                throw new NotSupportedException($"Autoplay for {rule.GetType().Name} requires a profile-specific input plan.");

            yield return new AutoplayInput(time.StartTime, note.Lane, true);

            var nextIndex = i + 1;
            while (nextIndex < notes.Length && notes[nextIndex].Note.Lane != note.Lane)
                nextIndex++;

            var next = nextIndex < notes.Length ? notes[nextIndex] : ((AutoplayNoteTime Time, ChartNote Note)?)null;
            var nextStart = next?.Time.StartTime;
            var hold = rule as HoldRule;
            var release = hold == null
                ? tapRelease(time.StartTime, nextStart)
                : time.EndTime + (hold.Configuration.EndMode == HoldEndMode.Automatic ? Time.ToMilliseconds(hold.Configuration.AutomaticEndOffset) : 0);

            if (hold != null && next is { } following && unwrap(following.Note.Rule) is MineRule && following.Time.StartTime <= release + 1)
                release = Math.Max(time.StartTime, following.Time.StartTime - 1);

            yield return new AutoplayInput(release, note.Lane, false);

            if (hold?.Configuration.TailOnOppositeControl == true)
            {
                yield return new AutoplayInput(release, note.Lane, true, 1);

                // Keep the opposite control distinct from a same-time forward head and release it before the next reversal.
                var nextReversal = next is { } later && unwrap(later.Note.Rule) is HoldRule && later.Time.StartTime <= release
                    ? later.Time.EndTime
                    : nextStart;
                yield return new AutoplayInput(tapRelease(release, nextReversal), note.Lane, false, 1);
            }
        }
    }

    internal static IEnumerable<AutoplayInput> PlanByLane(Chart chart, Func<ChartNote, AutoplayNoteTime> times,
                                                         Func<ChartNote, bool> isHold, Func<ChartNote, double, double?, double> holdRelease,
                                                         bool releaseTapAtSameTime = false)
        => ordered(planByLane(chart, times, isHold, holdRelease, releaseTapAtSameTime));

    private static IEnumerable<AutoplayInput> planByLane(Chart chart, Func<ChartNote, AutoplayNoteTime> times,
                                                        Func<ChartNote, bool> isHold, Func<ChartNote, double, double?, double> holdRelease,
                                                        bool releaseTapAtSameTime)
    {
        foreach (var lane in chart.Notes.GroupBy(note => note.Lane))
        {
            var notes = lane.Select(note => (Note: note, Time: times(note))).ToArray();
            for (var i = 0; i < notes.Length; i++)
            {
                var (note, time) = notes[i];
                var next = i + 1 < notes.Length ? notes[i + 1].Time.StartTime : (double?)null;
                var release = isHold(note)
                    ? holdRelease(note, time.EndTime, next)
                    : tapRelease(time.StartTime, next, releaseTapAtSameTime);
                yield return new AutoplayInput(time.StartTime, note.Lane, true);
                yield return new AutoplayInput(release, note.Lane, false);
            }
        }
    }

    internal static AutoplayNoteTime JudgementTimes(ChartNote note)
        => new(note.Id, Time.ToMilliseconds(note.StartTime), Time.ToMilliseconds(note.EndTime));

    private static double tapRelease(double press, double? next, bool releaseAtSameTime = false)
        => next == null || (releaseAtSameTime ? next < press : next <= press)
            ? press + 10
            : Math.Min(press + 10, press + (next.Value - press) * 0.9);

    private static IEnumerable<AutoplayInput> ordered(IEnumerable<AutoplayInput> inputs)
        => inputs.OrderBy(input => input.Time).ThenBy(input => input.Pressed);
}
