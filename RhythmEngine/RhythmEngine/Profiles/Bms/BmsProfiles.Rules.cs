using System.Collections.Immutable;
using RhythmEngine.Core;
using RhythmEngine.Profiles.Common;
using RhythmEngine.Profiles.Patterns;

namespace RhythmEngine.Profiles.Bms;

public static partial class BmsProfiles
{
    /// <summary>The minimum accuracy fractions for grades S through C.</summary>
    public static AccuracyGrades Grades { get; } = new(8.0 / 9, 7.0 / 9, 6.0 / 9, 5.0 / 9);

    public static ScoreGrade GradeFor(double accuracy, IReadOnlyDictionary<ResultId, int> results)
        => accuracy >= 1.0 - 1e-9 && new[] { BmsResults.GREAT, BmsResults.GOOD, BmsResults.BAD, BmsResults.POOR }.All(result => results.GetValueOrDefault(result) == 0)
            ? ScoreGrade.Perfect : Grades.GradeFor(accuracy, allowPerfect: false);

    /// <summary>Compiles the BMS gameplay variant with directional timing, note-local ranks and layered gauges.</summary>
    /// <param name="source">The chart after conversion to key-mode notes.</param>
    /// <param name="rules">Chart-wide scoring and arbitration policy.</param>
    /// <param name="timingFor">The resolved timing profile and scratch column classification for each note. Scratch timing for completion may apply to a column without directional controls.</param>
    /// <param name="gaugeFamily">Gauge tables for the converted layout.</param>
    /// <param name="total">The chart TOTAL in gauge percentage points, or null to use the gauge default.</param>
    /// <param name="fullGaugeOpportunities">The full chart's opportunity count for a practice excerpt, or null for a full chart.</param>
    /// <param name="collectKeySoundMarkers">Supplies host-mapped invisible keysound sources if the profile uses them.</param>
    public static (Chart Chart, SessionConfiguration Configuration, HoldPresentationMapping HoldPresentation) CompileGameplay(
        KeyChart source, BmsJudgementRules rules, Func<KeyNote, (BmsTimingProfile Timing, bool Scratch)> timingFor,
        BmsGaugeProfileFamily gaugeFamily, double? total, int? fullGaugeOpportunities,
        Func<IEnumerable<KeySoundMarker>> collectKeySoundMarkers)
    {
        long slowestWindow = 0;
        var chart = source.Compile(note =>
        {
            var (timing, scratch) = timingFor(note);
            slowestWindow = Math.Max(slowestWindow, timing.GetTiming(scratch, false).PassiveDeadline);
            return timing.CreateRule(note);
        }, note => CreateScoringOpportunities(note.Id, note.Kind));

        var lr2 = rules.UsesLr2Oraja;
        var gauge = lr2 ? BmsGaugeProfiles.CreateLr2Oraja(BmsGauge.Normal) : BmsGaugeProfiles.Create(BmsGauge.Normal, gaugeFamily);
        var calculator = new BmsGaugeCalculator(gauge, total, chart.ScorePlan.Opportunities.Length, gaugeFamily, fullGaugeOpportunities);
        var mines = source.Notes.Where(note => note.Kind == KeyNoteKind.Mine).ToImmutableDictionary(note => note.Id, note => note.MineDamage / 100.0);
        var health = BmsGaugeHealth.Create(mines, [calculator], [new HealthState(gauge.InitialHealth, false)]);

        // A completed score can leave empty-input windows pending after the last slow judgement window.
        var deadline = Math.Max(source.EndTime, source.Notes.Select(note => note.EndTime).DefaultIfEmpty(0).Max() + slowestWindow);
        var configuration = new SessionConfiguration("bms-ruleset-v1", CreateScore(rules.EmptyPoorBreaksCombo), health,
            rules.CreateCandidateSelector(chart, BmsSelection.Combo),
            context => context.Time >= deadline && context.Score.JudgedOpportunities == context.Plan.Opportunities.Length)
        {
            KeySounds = lr2 ? KeySoundPolicies.Lr2 : KeySoundPolicies.Beatoraja(chart, collectKeySoundMarkers()),
            Autoplay = static (compiled, times) => Autoplay.PlanInSourceOrder(compiled, times, static rule => rule),
        };
        return (chart, configuration, lr2 ? Lr2HoldPresentation : BeatorajaHoldPresentation);
    }

    public static ImmutableArray<InputCandidate> SelectCandidates(InputArbitrationContext context, Chart chart, BmsSelection selection)
    {
        var candidates = context.Candidates;
        var active = candidates.Where(c => c.Priority == 0 && !c.Shared).OrderBy(c => chart.Notes[c.NoteIndex].EndTime).FirstOrDefault();
        if (candidates.Any(c => c.Priority == 0 && !c.Shared))
            return [active, .. candidates.Where(c => c.Shared && chart.Notes[c.NoteIndex].Rule is HoldRule)];

        var selected = selectCandidate(candidates, selection, chart);
        return selected is { } target ? [.. candidates.Where(c => c.Shared), target] : [.. candidates.Where(c => c.Shared)];
    }

    public static ResultValue GetResultValue(ResultId result) => values[result];

    public static ScoreConfiguration CreateScore(bool emptyPoorBreaksCombo = false) => new(new ScoreState(), (state, context) =>
    {
        var result = context.Event;
        if (result.SuppressPenalty)
            return state with
            {
                AccuracyMaximum = state.AccuracyMaximum + (context.Opportunity is { } opportunity ? opportunity.MaximumAccuracy * opportunity.Weight : 0),
                JudgedOpportunities = state.JudgedOpportunities + (context.Opportunity == null ? 0 : 1),
            };

        if (result.Part == NoteParts.EMPTY || result.Result == BmsResults.MINE_HIT)
            state = state with { ResultCounts = state.ResultCounts.SetItem(result.Result, state.ResultCounts.GetValueOrDefault(result.Result) + 1) };
        if (result.Result == BmsResults.MINE_HIT)
            return state with { Combo = 0 };
        if (result.Part == NoteParts.EMPTY)
            return state with { Combo = emptyPoorBreaksCombo || result.Result == BmsResults.BAD ? 0 : state.Combo };

        return ProfileSupport.Accumulate(state, context, values);
    }, plan => plan.MaximumAccuracy);
}
