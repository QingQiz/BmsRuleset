using System.Collections.Immutable;
using RhythmEngine.Core;
using RhythmEngine.Profiles.Common;
using RhythmEngine.Profiles.Patterns;

namespace RhythmEngine.Profiles.Bms;

public static partial class BmsProfiles
{
    public static ImmutableArray<InputCandidate> SelectCandidates(InputArbitrationContext context, Chart chart, BmsSelection selection)
    {
        var candidates = context.Candidates;
        if (candidates.Length <= 1)
            return candidates;

        InputCandidate? active = null;
        foreach (var candidate in candidates)
        {
            // Equal end times retain the first candidate in source order.
            if (candidate.Priority == 0 && !candidate.Shared && (active == null || chart.Notes[candidate.NoteIndex].EndTime < chart.Notes[active.Value.NoteIndex].EndTime))
                active = candidate;
        }

        if (active is { } hold)
            return [hold, .. candidates.Where(c => c.Shared && chart.Notes[c.NoteIndex].Rule is HoldRule)];

        var selected = selectCandidate(candidates, selection, chart);
        return selected is { } target ? [.. candidates.Where(c => c.Shared), target] : [.. candidates.Where(c => c.Shared)];
    }

    public static ScoreConfiguration CreateScore(ResultRules scoring, bool emptyPoorBreaksCombo = false) => new(new ScoreState(), (state, context) =>
    {
        var result = context.Event;
        if (result.SuppressPenalty)
        {
            if (context.Opportunity is not { } opportunity)
                return state;

            return state with
            {
                AccuracyMaximum = state.AccuracyMaximum + opportunity.MaximumAccuracy * opportunity.Weight,
                JudgedOpportunities = state.JudgedOpportunities + 1,
            };
        }

        if (result.Part == NoteParts.EMPTY || result.Result == BmsResults.MINE_HIT)
        {
            var reset = result.Result == BmsResults.MINE_HIT || result.Result == BmsResults.BAD || emptyPoorBreaksCombo;
            return state with
            {
                Combo = reset ? 0 : state.Combo,
                ResultCounts = state.ResultCounts.SetItem(result.Result, state.ResultCounts.GetValueOrDefault(result.Result) + 1),
            };
        }

        return ProfileSupport.Accumulate(state, context, scoring.Values);
    }, plan => plan.TotalWeight * scoring.Values[BmsResults.PGREAT].Score);
}
