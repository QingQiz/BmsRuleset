using RhythmEngine.Core;
using RhythmEngine.Profiles.Common;

namespace RhythmEngine.Profiles.Bms;

/// <summary>Reusable BMS gameplay policies. Chart metadata and the per-attempt gauge seed are bound separately.</summary>
/// <param name="Timing">Judgement windows, arbitration and empty-input policy for the layout.</param>
/// <param name="Scoring">BMS result table and clear rules. PGREAT defines the best score and accuracy per unit weight.</param>
/// <param name="Gauge">Initial layer before any per-attempt gauge selection.</param>
/// <param name="GaugeFamily">Layout family used for chart-dependent recovery.</param>
public sealed record BmsGameplayRules(BmsJudgementRules Timing, ResultRules Scoring, BmsGaugeLayer Gauge, BmsGaugeProfileFamily GaugeFamily)
{
    /// <summary>Gameplay variants include layout and mod policies beyond the seven-key reference preset.</summary>
    private static readonly ProfileDescriptor descriptor = new("bms-ruleset-v1", "v1", EvidenceLevel.GameplayVariant,
        [], ["Directional and note-local timing, layered gauges and host-frame settlement; not a native client preset."]);

    /// <param name="source">Normalised notes and chart end in microseconds.</param>
    /// <param name="rank">Chart timing rank, defaulting to Normal.</param>
    /// <param name="exRank">Chart timing percentage overriding rank, or null when unspecified.</param>
    /// <param name="total">Recovery in percentage points, or null for the gauge default.</param>
    /// <param name="fullGaugeOpportunities">Full-chart opportunity count for a practice excerpt, or null for a complete chart.</param>
    /// <param name="noteMetadata">Optional local EXRANK and scratch-column classification. By default only directional lanes are scratches.</param>
    /// <param name="collectKeySoundMarkers">Optional invisible sample sources, requested only by profiles that use them.</param>
    public CompiledProfile Compile(KeyChart source, int rank = (int)BmsRank.Normal, double? exRank = null, double? total = null,
                                   int? fullGaugeOpportunities = null, Func<KeyNote, (double? ExRank, bool Scratch)>? noteMetadata = null,
                                   Func<IEnumerable<KeySoundMarker>>? collectKeySoundMarkers = null)
    {
        var defaultRate = Timing.ResolveRate(rank, exRank);
        var timings = new Dictionary<double, BmsTimingProfile>();
        var maximumAccuracy = Scoring.Values[BmsResults.PGREAT].Accuracy;
        // A lower grade can advance the chain even when the highest-scoring grade preserves it.
        var comboIncrements = Scoring.Values.Any(pair => pair.Value.Combo == ComboChange.Increment && Timing.AllowsGrade(pair.Key)) ? 1 : 0;
        long slowestWindow = 0;
        var chart = source.Compile(note =>
        {
            var (localRank, scratch) = noteMetadata?.Invoke(note) ?? (null, note.Directional);
            var rate = localRank is { } local ? Timing.RateForExRank(local) : defaultRate;
            if (!timings.TryGetValue(rate, out var timing))
                timings.Add(rate, timing = Timing.GetProfile(rate));

            // Some layouts have scratch columns without directional controls. They still gate completion.
            slowestWindow = Math.Max(slowestWindow, timing.GetTiming(scratch, false).PassiveDeadline);
            return timing.CreateRule(note);
        }, note => BmsProfiles.CreateScoringOpportunities(note.Id, note.Kind, maximumAccuracy, comboIncrements));

        var health = BmsGaugeHealth.Create(source, Gauge, total, chart.ScorePlan.Opportunities.Length, GaugeFamily, fullGaugeOpportunities);
        var lr2 = Timing.UsesLr2Oraja;
        // A completed score can leave empty-input windows pending after the last slow judgement window.
        var deadline = Math.Max(source.EndTime, source.Notes.Select(note => note.EndTime).DefaultIfEmpty(0).Max() + slowestWindow);
        var configuration = new SessionConfiguration(descriptor.Id, BmsProfiles.CreateScore(Scoring, Timing.EmptyPoorBreaksCombo), health,
            Timing.CreateCandidateSelector(chart, BmsSelection.Combo), completeAfterScoring(deadline))
        {
            KeySounds = lr2 ? KeySoundPolicies.Lr2 : KeySoundPolicies.Beatoraja(chart, collectKeySoundMarkers?.Invoke()),
            Autoplay = static (compiled, times) => Autoplay.PlanInSourceOrder(compiled, times, static rule => rule),
        };
        return new CompiledProfile(chart, configuration, descriptor)
        {
            Results = Scoring,
            SettleHold = BmsProfiles.HoldSettlements(chart.ScorePlan),
            EventKind = BmsProfiles.EventKind,
            HoldPresentation = lr2 ? BmsProfiles.Lr2HoldPresentation : BmsProfiles.BeatorajaHoldPresentation,
        };
    }

    // Keep the session delegate independent of chart conversion callbacks and their source objects.
    private static Func<SessionCompletionContext, bool> completeAfterScoring(long deadline)
        => context => context.Time >= deadline && context.Score.JudgedOpportunities == context.Plan.Opportunities.Length;
}
