using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using RhythmEngine.Core;
using RhythmEngine.Hosting;
using RhythmEngine.Profiles.Common;
using osu.Framework.Bindables;
using osu.Game.Beatmaps;
using osu.Game.Rulesets.BmsRuleset.Beatmaps;
using osu.Game.Rulesets.BmsRuleset.Beatmaps.Objects;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement.Framework;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement.Profiles;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Mods;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Scoring.Events;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;
using JudgementResult = osu.Game.Rulesets.Judgements.JudgementResult;

namespace osu.Game.Rulesets.BmsRuleset.Gameplay.Scoring;

public partial class BmsScoreProcessor : ScoreProcessor
{
    private GameplayProfile profile = BmsGameplayProfile.INSTANCE;

    public BmsScoreProcessor()
        : base(new BmsRuleset())
    {
        Mods.BindValueChanged(change => profile = GameplayProfile.FromMods(change.NewValue), true);
    }

    private static readonly Action<JudgementResult, int> set_combo_after = typeof(JudgementResult)
        .GetProperty(nameof(JudgementResult.ComboAfterJudgement))!.GetSetMethod(true)!
        .CreateDelegate<Action<JudgementResult, int>>();

    private static readonly Action<JudgementResult, int> set_highest_combo_after = typeof(JudgementResult)
        .GetProperty(nameof(JudgementResult.HighestComboAfterJudgement))!.GetSetMethod(true)!
        .CreateDelegate<Action<JudgementResult, int>>();

    internal ScoreState EngineScore { get; private set; } = new();
    private bool engineCompleted;

    /// <summary>Engine counts are authoritative only during synchronous projection, not when a spectator header replaces framework statistics.</summary>
    private bool projectingScore;

    internal void ApplyEngineState(SessionFrame frame)
    {
        ApplyEngineScore(frame.Score);
        engineCompleted = frame.Completed;
    }

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "updateScore")]
    private static extern void updateScore(ScoreProcessor processor);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "updateRank")]
    private static extern void updateRank(ScoreProcessor processor);

    internal BmsEngineChart EngineChart { get; private set; } = null!;
    private readonly List<BmsJudgementEvent> judgementEvents = [];
    /// <summary>Actual song times in milliseconds, including the original press time of empty inputs.</summary>
    private readonly List<double> timingTimes = [];
    private readonly List<HitEvent> timingHitEvents = [];

    public IReadOnlyList<BmsJudgementEvent> JudgementEvents => judgementEvents;

    public int ScoringJudgementEventCount => EngineScore.JudgedOpportunities;

    /// <summary>
    ///     Changes whenever the result-count dictionary changes.
    /// </summary>
    public long StatisticsVersion { get; private set; }

    internal bool IsRebuildingReplay { get; set; }

    internal void ResetReplayState()
    {
        // The framework deliberately locks failed ranks until a new play is created.
        ((Bindable<ScoreRank>)Rank).Value = ScoreRank.X;
        Reset(false);
        ((BindableBool)HasCompleted).Value = false;
    }

    public event Action<BmsTimingObservation>? NonConsumingJudgementRegistered;

    public override void ApplyBeatmap(IBeatmap beatmap)
    {
        EngineChart = new BmsEngineChart((BmsBeatmap)beatmap, profile);
        // Bind only the playable conversion. Per-note ordering wrappers can share the same immutable timing table.
        var windows = new Dictionary<(TimingWindows Head, long Deadline), HitWindows>();
        foreach (var note in EngineChart.Objects)
        {
            var timing = EngineChart.TimingFor(note);
            var key = (timing.HeadWindows, timing.HeadDeadline);
            if (!windows.TryGetValue(key, out var head))
                windows.Add(key, head = profile.CreateHitWindows(note, timing, NoteParts.HEAD));
            note.HitWindows = head;
        }

        base.ApplyBeatmap(beatmap);
    }

    public override int GetBaseScoreForResult(HitResult result) => (int)(profile.ValueFor(result)?.Accuracy ?? 0);

    public override ScoreRank RankFromScore(double accuracy, IReadOnlyDictionary<HitResult, int> results)
        => projectingScore && ReferenceEquals(results, ScoreResultCounts)
            ? profile.RankFromScore(accuracy, EngineScore.ResultCounts)
            : profile.RankFromScore(accuracy, results);

    public override double AccuracyCutoffFromRank(ScoreRank rank) => profile.AccuracyCutoffFromRank(rank);

    public void RegisterNonConsumingJudgement(HitResult result, double eventTime, double expectedTime, RhythmEngine.Core.JudgementResult engineResult)
    {
        ApplyEngineScore(engineResult.Score);
        StatisticsVersion++;
        var judgement = engineResult.Event;
        var judgementEvent = BmsJudgementEvent.FromInput(EngineChart.Rules.EventKind(judgement), result, eventTime, expectedTime, judgement);
        addJudgementEvent(judgementEvent);
        if (!IsRebuildingReplay)
            NonConsumingJudgementRegistered?.Invoke(judgementEvent.TimingObservations[0]);
    }

    /// <summary>
    ///     Applies a separate CN/HCN endpoint without requiring the source drawable to complete.
    /// </summary>
    public BmsLongNoteJudgementResult ApplySyntheticLongNoteEndpoint(BmsLongNoteEndpointResult endpointResult, bool suppressPenalty,
                                                                     RhythmEngine.Core.JudgementResult engineResult)
    {
        var endpoint = createEndpoint(endpointResult.Source, endpointResult.Kind);
        var result = new BmsLongNoteJudgementResult(endpoint, endpoint.CreateJudgement(), [endpointResult])
        {
            Type = endpointResult.Result,
            SuppressPenalty = suppressPenalty,
            EngineResult = engineResult,
        };
        result.SetTiming(endpointResult.ApplicationTime, endpointResult.GameplayRate);
        ApplyResult(result);
        return result;
    }

    public override void PopulateScore(ScoreInfo score)
    {
        base.PopulateScore(score);
        score.HitEvents = timingHitEvents;

        // Attribution (e.g. which gauge an Auto Gauge run resolved to) is owned by the mods
        // that introduce the behaviour, so the score processor stays free of gauge-specific logic.
        foreach (var mod in Mods.Value.OfType<IApplicableToScorePopulation>())
            mod.ApplyToScore(score);

        BmsModPaused.ApplyToScore(score);
    }

    protected override void Update()
    {
        if (HasCompleted is BindableBool bb)
            bb.Value = engineCompleted;
    }

    protected override void Reset(bool storeResults)
    {
        if (storeResults)
        {
            EngineScore = EngineScore with { Score = EngineChart.MaximumScore };
            var plan = EngineChart.Chart.ScorePlan;
            HighestCombo.Value = plan.MaximumCombo;
            foreach (var tick in plan.Ticks)
            {
                var result = profile.HitResultFor(tick.Result);
                ScoreResultCounts[result] = ScoreResultCounts.GetValueOrDefault(result) + tick.Count;
            }

            var statistics = GetScoreProcessorStatistics();
            statistics.BaseScore = statistics.MaximumBaseScore = plan.MaximumAccuracy;
            SetScoreProcessorStatistics(statistics);
        }

        base.Reset(storeResults);
        EngineScore = EngineChart.Configuration.Score.InitialState;
        engineCompleted = false;
        TotalScoreWithoutMods.Value = 0;
        judgementEvents.Clear();
        timingTimes.Clear();
        timingHitEvents.Clear();
        StatisticsVersion++;
    }

    protected override double ComputeTotalScore(double comboProgress, double accuracyProgress, double bonusPortion)
        => StandardisedScore(EngineScore.Score, EngineChart?.MaximumScore ?? 0);

    internal static double StandardisedScore(double score, double maximum) => maximum > 0 ? 1_000_000 * score / maximum : 0;

    // The engine already applies the scoring policy's combo contribution.
    protected override double GetComboScoreChange(JudgementResult result) => 0;

    protected override void ApplyScoreChange(JudgementResult result)
    {
        StatisticsVersion++;
        if (IsSimulating)
            return;

        if (result is not BmsJudgementResult { EngineResult: { } engine })
            throw new InvalidOperationException("Gameplay scoring requires an engine judgement.");

        ApplyEngineScore(engine.Score);
        set_combo_after(result, engine.Score.Combo);
        set_highest_combo_after(result, engine.Score.MaximumCombo);
    }

    internal void ApplyEngineScore(ScoreState state)
    {
        if (ReferenceEquals(EngineScore, state))
            return;

        var countsChanged = !ReferenceEquals(EngineScore.ResultCounts, state.ResultCounts);
        EngineScore = state;
        StatisticsVersion++;
        Combo.Value = state.Combo;
        HighestCombo.Value = state.MaximumCombo;
        SetScoreProcessorStatistics(new ScoreProcessorStatistics
        {
            BaseScore = state.AccuracyPoints,
            MaximumBaseScore = state.AccuracyMaximum,
            AccuracyJudgementCount = profile.AccuracyJudgementCount(state),
        });
        ScoreResultCounts.Clear();

        foreach (var (id, count) in state.ResultCounts)
        {
            var result = profile.HitResultFor(id);
            if (result != HitResult.None)
                ScoreResultCounts[result] = ScoreResultCounts.GetValueOrDefault(result) + count;
        }

        projectingScore = true;
        try
        {
            var previousAccuracy = Accuracy.Value;
            updateScore(this);
            // Accuracy.ValueChanged normally refreshes rank, but a mine can disqualify a perfect grade without changing accuracy.
            if (countsChanged && Accuracy.Value == previousAccuracy)
                updateRank(this);
        }
        finally
        {
            projectingScore = false;
        }
    }

    protected override void RemoveScoreChange(JudgementResult result)
        => throw new NotSupportedException("Rewind must rebuild the engine session from recorded inputs.");

    protected override HitEvent CreateHitEvent(JudgementResult result)
    {
        var frameworkEvent = base.CreateHitEvent(result);
        var judgementEvent = createJudgementEvent((BmsJudgementResult)result);
        var timingHitEvent = addJudgementEvent(judgementEvent, result.HitObject);

        if (judgementEvent.SuppressPenalty)
            return frameworkEvent;

        return BmsJudgementEventProjection.CreateTimingHitEvent(
            judgementEvent.TimingObservations[^1],
            timingHitEvent!.Value.HitObject,
            frameworkEvent.LastHitObject);
    }

    protected override IEnumerable<HitObject> EnumerateHitObjects(IBeatmap beatmap)
        => EngineChart.Chart.ScorePlan.Opportunities.Select(opportunity =>
        {
            var note = EngineChart.Objects[opportunity.NoteId];
            return note is BmsLongNote longNote
                ? createEndpoint(longNote, opportunity.Part == NoteParts.HEAD ? BmsLongNoteEndpointKind.Head : BmsLongNoteEndpointKind.Tail)
                : note;
        }).Order(JudgementOrderComparer.DEFAULT);

    private BmsNote createEndpoint(BmsLongNote note, BmsLongNoteEndpointKind kind)
    {
        var isTail = kind == BmsLongNoteEndpointKind.Tail;
        var endpoint = BmsJudgementEventProjection.CreateTimingNote(note.Column, isTail ? note.EndTime : note.StartTime, isTail);
        endpoint.Beatmap = note.Beatmap;
        endpoint.HitWindows = profile.CreateHitWindows(note, EngineChart.TimingFor(note), isTail ? NoteParts.TAIL : NoteParts.HEAD);
        return endpoint;
    }

    private HitEvent? addJudgementEvent(BmsJudgementEvent judgementEvent, HitObject? sourceHitObject = null)
    {
        judgementEvents.Add(judgementEvent);
        if (judgementEvent.SuppressPenalty)
            return null;

        HitEvent? lastTimingHitEvent = null;

        foreach (var observation in judgementEvent.TimingObservations)
        {
            var insertionIndex = findTimingInsertionIndex(observation.ActualTime);
            // Short notes already have the correct timing anchor. Only detached events
            // and long-note endpoints need a projected object for the timing timeline.
            var hitObject = sourceHitObject is BmsNote or BmsLandmine
                ? sourceHitObject
                : BmsJudgementEventProjection.CreateTimingHitObject(judgementEvent.Source, observation);

            var previous = insertionIndex == 0 ? null : timingHitEvents[insertionIndex - 1].HitObject;
            var hit = BmsJudgementEventProjection.CreateTimingHitEvent(observation, hitObject, previous);
            timingTimes.Insert(insertionIndex, observation.ActualTime);
            timingHitEvents.Insert(insertionIndex, hit);
            lastTimingHitEvent = hit;

            // A late LN head changes only its immediate successor's predecessor.
            if (insertionIndex + 1 < timingHitEvents.Count)
            {
                var next = timingHitEvents[insertionIndex + 1];
                timingHitEvents[insertionIndex + 1] = new HitEvent(next.TimeOffset, next.GameplayRate, next.Result, next.HitObject, hitObject, next.Position);
            }
        }

        return lastTimingHitEvent;
    }

    private int findTimingInsertionIndex(double actualTime)
    {
        if (timingTimes.Count == 0 || timingTimes[^1] <= actualTime)
            return timingTimes.Count;

        var low = 0;
        var high = timingTimes.Count;

        // Match OrderBy's stable ordering by placing equal-time observations after existing entries.
        while (low < high)
        {
            var middle = low + (high - low) / 2;

            if (timingTimes[middle] <= actualTime)
                low = middle + 1;
            else
                high = middle;
        }

        return low;
    }

    private static BmsJudgementEvent createJudgementEvent(BmsJudgementResult result)
    {
        if (result is BmsLongNoteJudgementResult hold)
        {
            var endpoints = hold.EndpointResults;
            return BmsJudgementEvent.FromHold(BmsJudgementSource.From(endpoints.Count > 1 ? endpoints[0].Source : result.HitObject),
                result.Type, endpoints, hold.SuppressPenalty);
        }

        return BmsJudgementEvent.FromNote(result.HitObject, result.Type, result.EventTime, result.GameplayRate, result.EngineResult!.Event);
    }

    private class JudgementOrderComparer : IComparer<HitObject>
    {
        public static readonly JudgementOrderComparer DEFAULT = new();

        public int Compare(HitObject? x, HitObject? y)
        {
            if (ReferenceEquals(x, y)) return 0;
            if (x == null) return -1;
            if (y == null) return 1;

            var result = x.GetEndTime().CompareTo(y.GetEndTime());
            if (result != 0)
                return result;

            // Native BMS should judge objects with identical end times in chart/lane order.
            if (x is BmsHitObject bx && y is BmsHitObject by)
                return bx.Column.CompareTo(by.Column);

            return 0;
        }
    }
}
