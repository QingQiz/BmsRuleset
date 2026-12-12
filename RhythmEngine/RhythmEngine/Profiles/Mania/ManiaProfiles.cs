using System.Collections.Immutable;
using RhythmEngine.Core;
using RhythmEngine.Profiles.Common;
using RhythmEngine.Profiles.Patterns;

namespace RhythmEngine.Profiles.Mania;

/// <summary>Timing, difficulty and session options shared by the mania profile compilers.</summary>
/// <param name="OverallDifficulty">Chart overall difficulty from 0 through 10. Defaults to 8 and determines the base timing windows.</param>
/// <param name="DrainRate">Chart HP difficulty from 0 through 10. Defaults to 5 and affects judgement health changes and recovery calibration.</param>
/// <param name="ClockRate">Playback rate multiplier applied to the base windows in song time. Defaults to 1.</param>
/// <param name="DifficultyMultiplier">Timing difficulty multiplier used as a divisor of the windows. Defaults to 1.</param>
/// <param name="Converted">Whether to use the converted-chart windows when classic timing is in effect. Defaults to false.</param>
/// <param name="DrainStartTime">Song time in microseconds from which to start the recovery calibration simulation. Defaults to zero.</param>
/// <param name="ClassicHitWindows">Whether the osu!lazer profile uses classic head timing windows. Defaults to false. The osu!stable profile always uses classic windows.</param>
/// <param name="FrameJudgements">Whether the osu!lazer profile processes overdue timers at the sampled frame time in drawable order. Defaults to false for deadline-based processing.</param>
public sealed record ManiaOptions(
    double OverallDifficulty = 8,
    double DrainRate = 5,
    double ClockRate = 1,
    double DifficultyMultiplier = 1,
    bool Converted = false,
    long DrainStartTime = 0,
    bool ClassicHitWindows = false,
    bool FrameJudgements = false);

public static class ManiaProfiles
{
    /// <summary>Shared mania bands; a run of only Perfect and Great may also earn the top grade.</summary>
    private static readonly AccuracyGrades grades = new(.95, .9, .8, .7) { IsPerfect = isPerfect };

    private static bool isPerfect(AccuracyGrades bands, double accuracy, IReadOnlyDictionary<ResultId, int> counts)
    {
        if (accuracy >= 1) return true;

        return accuracy >= bands.S && counts.GetValueOrDefault(ManiaResults.GOOD) == 0
                                   && counts.GetValueOrDefault(ManiaResults.OK) == 0
                                   && counts.GetValueOrDefault(ManiaResults.MEH) == 0
                                   && counts.GetValueOrDefault(ManiaResults.MISS) == 0;
    }

    private static ClearAchievement achievementFor(ClearStatistics play, bool stable)
    {
        // Stable's tick count depends on press/release offsets. Only lazer requires the exact chart maximum.
        if (play.MaximumCombo == 0 || (!stable && play.PeakCombo != play.MaximumCombo) || play.Has(ManiaResults.MISS)
            || play.Has(ManiaResults.COMBO_BREAK) || play.Has(ManiaResults.HOLD_BREAK))
            return ClearAchievement.Clear;
        if (play.Has(ManiaResults.GOOD) || play.Has(ManiaResults.OK) || play.Has(ManiaResults.MEH))
            return ClearAchievement.FullCombo;
        if (play.Has(ManiaResults.GREAT)) return ClearAchievement.Perfect;

        return play.Has(ManiaResults.PERFECT) ? ClearAchievement.Max : ClearAchievement.FullCombo;
    }

    /// <summary>Base scoring, accuracy and combo values for osu!lazer mania judgement grades.</summary>
    private static readonly ImmutableDictionary<ResultId, ResultValue> lazer_values = ProfileSupport.Values(
        (ManiaResults.PERFECT, 305, 305, ComboChange.Increment), (ManiaResults.GREAT, 300, 300, ComboChange.Increment),
        (ManiaResults.GOOD, 200, 200, ComboChange.Increment), (ManiaResults.OK, 100, 100, ComboChange.Increment),
        (ManiaResults.MEH, 50, 50, ComboChange.Increment), (ManiaResults.MISS, 0, 0, ComboChange.Reset));

    /// <summary>Result semantics for standardised mania play.</summary>
    public static ResultRules LazerResults { get; } = new(lazer_values, grades, static play => achievementFor(play, false));

    /// <summary>Base scoring, accuracy and combo values for osu!stable mania judgement grades.</summary>
    private static readonly ImmutableDictionary<ResultId, ResultValue> stable_values = ProfileSupport.Values(
        (ManiaResults.PERFECT, 320, 300, ComboChange.Increment), (ManiaResults.GREAT, 300, 300, ComboChange.Increment),
        (ManiaResults.GOOD, 200, 200, ComboChange.Increment), (ManiaResults.OK, 100, 100, ComboChange.Increment),
        (ManiaResults.MEH, 50, 50, ComboChange.Increment), (ManiaResults.MISS, 0, 0, ComboChange.Reset));

    /// <summary>Result semantics for legacy ScoreV1 play.</summary>
    public static ResultRules StableResults { get; } = new(stable_values, grades, static play => achievementFor(play, true));

    /// <summary>Visual feedback by hold state. A recovered hold animates and lights up with a dimmed body and a scrolling head.</summary>
    private static readonly HoldFeedbackPolicy hold_feedback = new(HoldFeedback.All, HoldFeedback.None, HoldFeedback.AnimateBody | HoldFeedback.HoldLight);

    private static HoldPresentation presentLazerHold(KeyNoteKind kind, NoteSnapshot snapshot, in HoldPresentationContext context)
        => presentHold(snapshot, context, stable: false);

    private static HoldPresentation presentStableHold(KeyNoteKind kind, NoteSnapshot snapshot, in HoldPresentationContext context)
        => presentHold(snapshot, context, stable: true);

    private static HoldPresentation presentHold(NoteSnapshot snapshot, in HoldPresentationContext context, bool stable)
    {
        var head = snapshot.Parts.Single(part => part.Part == NoteParts.HEAD);
        var tail = snapshot.Parts.Single(part => part.Part == NoteParts.TAIL);
        var body = snapshot.Parts.Single(part => part.Part == NoteParts.BODY);
        var broken = body.Reason == HoldReasons.DROP;
        var feedback = hold_feedback.Resolve(body.Active && context.Held, broken);
        // Stable leaves the dimmed remainder of a recovered hold on screen after the tail hit.
        var keepSettledBody = stable && broken && tail.Resolved && tail.Result is { } grade && grade != ManiaResults.MISS
                              && context.Time < context.EndTime;
        var keepBody = !tail.Resolved || keepSettledBody;
        return new HoldPresentation(head.Resolved, keepBody, !keepBody, true,
            keepSettledBody ? context.EndTime : context.EndTime + Time.ToMilliseconds(context.TailDeadline) + 100)
        {
            PrepareHeadPin = head.Resolved && !tail.Resolved,
            HeadReached = context.Time >= context.StartTime,
            KeepVisibleAfterHit = keepBody,
        }.WithHoldFeedback(feedback, head.Resolved);
    }

    public static CompiledProfile CreateLazer(KeyChart source, ManiaOptions? options = null) => compile(source, options ?? new ManiaOptions(), false);

    public static CompiledProfile CreateStable(KeyChart source, ManiaOptions? options = null) => compile(source, options ?? new ManiaOptions(), true);

    private static readonly ProfileDescriptor stable_descriptor = createDescriptor(true);
    private static readonly ProfileDescriptor lazer_descriptor = createDescriptor(false);

    private static ProfileDescriptor createDescriptor(bool stable)
    {
        var id = stable ? "osu-stable-mania-score-v1" : "osu-lazer-mania-standardised";
        return new ProfileDescriptor(id, stable ? "osu-stable-3adc2d001aac" : "9a10d935b05a3b896f4bd811d620f2023331db93",
            stable ? EvidenceLevel.StaticBinary : EvidenceLevel.PublicSource,
            stable
                ?
                [
                    "https://m1.ppy.sh/r/osu!install.exe", "https://github.com/ppy/osu-wiki/blob/master/wiki/Gameplay/Judgement/osu!mania/en.md",
                    "https://github.com/ppy/osu-wiki/blob/master/wiki/Gameplay/Score/ScoreV1/osu!mania/en.md"
                ]
                : ["https://github.com/ppy/osu/tree/9a10d935b05a3b896f4bd811d620f2023331db93/osu.Game.Rulesets.Mania"],
            [
                stable
                    ? "Pins original CIL hold resolution and score/Bonus/Combo/HP arithmetic, with static manager/calibration comparisons. Binary-equivalent input uses integer millisecond chart times and the stable song clock; complete frame/input routing remains outside the CIL fixture."
                    : "Normal gameplay; mod-specific score multipliers and pre-v8 beatmap break drain are not inferred from difficulty values.",
            ]);
    }

    private static CompiledProfile compile(KeyChart source, ManiaOptions options, bool stable)
    {
        ProfileSupport.RequireRange(options.DrainRate, 0, 10, nameof(options.DrainRate));
        var windows = CreateHitWindows(options, stable);
        var chart = compileChart(source, windows, stable);
        var score = stable ? stableScore(chart.ScorePlan) : lazerScore(chart.ScorePlan);
        var health = createHealth(options.DrainRate, stable, ManiaHealthCalibration.ComputeRecoveryMultiplier(source, options.DrainRate, options.DrainStartTime, !stable));
        var descriptor = stable ? stable_descriptor : lazer_descriptor;
        return new CompiledProfile(chart, new SessionConfiguration(descriptor.Id, score, health, context =>
                !stable && context.State.Held == context.State.PreviouslyHeld ? [] : ProfileSupport.Oldest(context),
            ProfileSupport.CompleteAfter(source.EndTime))
        {
            KeySounds = stable ? KeySoundPolicies.ManiaStable : KeySoundPolicies.ManiaLazer,
            Autoplay = stable ? planStableAutoplay : static (compiled, times) =>
                Autoplay.PlanInSourceOrder(compiled, times, static rule => ((OrderedNoteRule)rule).Inner),
            Retirement = stable ? null : (OrderedNoteRule.RetirementBoundaryAfterHit, OrderedNoteRule.Retire),
            FrameTimerOrder = !stable && options.FrameJudgements ? compareDrawableOrder : null,
            ReplayFrameInterval = !stable && options.FrameJudgements ? 16 : null,
        }, descriptor)
        {
            Results = stable ? StableResults : LazerResults,
            HoldPresentation = stable ? presentStableHold : presentLazerHold,
            // Stable emits only the final tail grade; it is the hold's sole scored result.
            SettleHold = stable
                ? static (after, _) => new HoldSettlement(HoldSettlementKind.Main, after.Parts.Single(p => p.Part == NoteParts.TAIL))
                : HoldSettlement.Independent,
        };
    }

    private static IEnumerable<AutoplayInput> planStableAutoplay(Chart chart, IEnumerable<AutoplayNoteTime> source)
    {
        var times = source.ToDictionary(note => note.NoteId);
        return Autoplay.PlanByLane(chart, note => times[note.Id], static note => note.Rule is StableManiaHoldRule,
            static (_, tail, _) => tail, releaseTapAtSameTime: true);
    }

    private static int compareDrawableOrder(ChartNote a, ChartNote b)
    {
        var lane = a.Lane.CompareTo(b.Lane);
        if (lane != 0)
            return lane;
        var time = b.StartTime.CompareTo(a.StartTime);
        return time != 0 ? time : b.Id.CompareTo(a.Id);
    }

    /// <summary>Base press windows shared by rule compilation and chart rating.</summary>
    public static TimingWindows CreateHitWindows(ManiaOptions options, bool stable)
    {
        ProfileSupport.RequireRange(options.OverallDifficulty, 0, 10, nameof(options.OverallDifficulty));
        ProfileSupport.RequireRange(options.ClockRate, 0.01, 100, nameof(options.ClockRate));
        ProfileSupport.RequireRange(options.DifficultyMultiplier, 0.01, 100, nameof(options.DifficultyMultiplier));
        var od = options.OverallDifficulty;
        var scale = options.ClockRate / options.DifficultyMultiplier;
        var classicHitWindows = stable || options.ClassicHitWindows;
        var bounds = classicHitWindows && options.Converted
            ? new[] { 16.0, Math.Round(od) > 4 ? 34 : 47, Math.Round(od) > 4 ? 67 : 77, 97, 121, 158 }
            : [classicHitWindows ? 16 : ProfileSupport.DifficultyRange(od, 22.4, 19.4, 13.9), 64 - 3 * od, 97 - 3 * od, 127 - 3 * od, 151 - 3 * od, 188 - 3 * od];
        bounds = bounds.Select(w => Math.Floor(w * scale) + 0.5).ToArray();
        return ProfileSupport.Symmetric((ManiaResults.PERFECT, bounds[0]), (ManiaResults.GREAT, bounds[1]), (ManiaResults.GOOD, bounds[2]),
            (ManiaResults.OK, bounds[3]), (ManiaResults.MEH, bounds[4]), (ManiaResults.MISS, bounds[5]));
    }

    // Release compilation-only lane/rule lookups before creating runtime delegates.
    private static Chart compileChart(KeyChart source, TimingWindows windows, bool stable)
    {
        if (stable && source.Notes.Any(n => n.Kind == KeyNoteKind.Hold && n.EndTime <= n.StartTime))
            throw new ArgumentException("Mania holds require a positive duration.", nameof(source));

        var laneStarts = stable
            ? null
            : source.Notes.GroupBy(n => n.Lane)
                .ToDictionary(g => g.Key, g => g.Select(n => n.StartTime).Distinct().Order().ToImmutableArray());
        ImmutableArray<long> stableWindows = stable ? [.. windows.Entries.Select(window => window.Late - 500)] : [];
        var tail = stable ? null : new TimingWindows(windows.Entries.Select(w => w with { Early = w.Early * 3 / 2, Late = w.Late * 3 / 2 }));
        var rules = new Dictionary<KeyNoteKind, INoteTiming>();
        return source.Compile(note =>
        {
            if (!rules.TryGetValue(note.Kind, out var rule))
                rules.Add(note.Kind, rule = createRule(note.Kind, windows, tail, stableWindows, stable));
            if (stable)
                return rule;

            var starts = laneStarts![note.Lane];
            var next = starts.BinarySearch(note.StartTime) + 1;
            return new OrderedNoteRule(rule, next < starts.Length ? starts[next] : null);
        }, note => scoringOpportunities(note, stable), stable
            ? source.Notes.Where(n => n.Kind == KeyNoteKind.Hold)
                .Select(n => new ComboTicks(n.Id, ManiaResults.HOLD_TICK, StableManiaHoldRule.MaximumTicks(n, stableWindows[^1])))
                .Where(ticks => ticks.Count > 0)
            : null);
    }

    private static INoteTiming createRule(KeyNoteKind kind, TimingWindows windows, TimingWindows? tail, ImmutableArray<long> stableWindows, bool stable)
    {
        var late = windows.Entries[stable ? 3 : 4].Late;

        if (kind == KeyNoteKind.Tap)
        {
            return new TapRule(new TapConfiguration(windows, stable ? stableWindows[3] - 1 : late, ManiaResults.MISS,
                BlockResolvedUntilStart: stable));
        }

        if (kind != KeyNoteKind.Hold)
            throw ProfileSupport.Unsupported(stable ? "osu!stable mania" : "osu!lazer mania", kind);

        if (stable)
            return new StableManiaHoldRule(stableWindows);

        var config = new HoldConfiguration(windows, tail!, late, late * 3 / 2, ManiaResults.MISS, ManiaResults.PERFECT, ManiaResults.MISS,
            HoldEndMode.Release, HoldDropMode.Recover,
            evaluation => new NoteEmission(NoteParts.TAIL, resolveGrade(evaluation), evaluation.Note.EndTime, evaluation.TailOffset))
        {
            MissedHead = MissedHeadMode.Recover,
            ObserveActiveInput = true, // A resolved head can resume the hold without consuming the press.
            LatestRecoveryOffset = late,
            BreakResult = ManiaResults.COMBO_BREAK,
        };
        return new HoldRule(config);

        ResultId resolveGrade(HoldEvaluation evaluation)
        {
            if (evaluation.Resolution is HoldResolution.Timeout or HoldResolution.MissedHead or HoldResolution.Drop)
                return ManiaResults.MISS;
            if (evaluation.TailResult == ManiaResults.MISS)
                return ManiaResults.MISS;
            if (evaluation.Broken || evaluation.HeadResult == ManiaResults.MISS)
                return ManiaResults.MEH;

            return evaluation.TailResult;
        }
    }

    private static ImmutableArray<ScoringOpportunity> scoringOpportunities(KeyNote note, bool stable) => note.Kind switch
    {
        KeyNoteKind.Tap => [new ScoringOpportunity(note.Id, NoteParts.TAP, stable ? 300 : 305)],
        KeyNoteKind.Hold when stable => [new ScoringOpportunity(note.Id, NoteParts.TAIL, 300)],
        KeyNoteKind.Hold => [new ScoringOpportunity(note.Id, NoteParts.HEAD, 305), new ScoringOpportunity(note.Id, NoteParts.TAIL, 305)],
        _ => [],
    };

    private static ScoreConfiguration stableScore(ScorePlan plan)
    {
        return new ScoreConfiguration(new ScoreState { Bonus = 100 }, (state, context) =>
        {
            var nativeCombo = state.Combo & ushort.MaxValue;
            var resetBonus = nativeCombo != 0 && nativeCombo % 384 == 0;

            if (context.Event.Result == ManiaResults.HOLD_TICK)
            {
                return state with
                {
                    Combo = state.Combo + 1, MaximumCombo = Math.Max(state.MaximumCombo, state.Combo + 1),
                    Bonus = resetBonus ? 100 : state.Bonus,
                    ResultCounts = state.ResultCounts.SetItem(ManiaResults.HOLD_TICK, state.ResultCounts.GetValueOrDefault(ManiaResults.HOLD_TICK) + 1),
                };
            }

            if (context.Event.Result == ManiaResults.HOLD_BREAK)
                return state with
                {
                    Combo = 0, Bonus = resetBonus ? 100 : state.Bonus,
                    ResultCounts = state.ResultCounts.SetItem(ManiaResults.HOLD_BREAK, state.ResultCounts.GetValueOrDefault(ManiaResults.HOLD_BREAK) + 1),
                };
            if (context.Opportunity == null)
                return state;

            var result = context.Event.Result;
            var bonus = result switch
            {
                var id when id == ManiaResults.PERFECT => Math.Min(100, state.Bonus + 2),
                var id when id == ManiaResults.GREAT => Math.Min(100, state.Bonus + 1),
                var id when id == ManiaResults.GOOD => Math.Max(0, state.Bonus - 8),
                var id when id == ManiaResults.OK => Math.Max(0, state.Bonus - 24),
                var id when id == ManiaResults.MEH => Math.Max(0, state.Bonus - 44),
                _ => 0,
            };
            if (resetBonus)
                bonus = 100;
            var bonusValue = result switch
            {
                var id when id == ManiaResults.PERFECT || id == ManiaResults.GREAT => 32,
                var id when id == ManiaResults.GOOD => 16,
                var id when id == ManiaResults.OK => 8,
                var id when id == ManiaResults.MEH => 4,
                _ => 0,
            };
            var value = stable_values[result].Score;
            var next = ProfileSupport.Accumulate(state, context, stable_values);
            var delta = 500000.0 / plan.Opportunities.Length * (value + bonusValue * Math.Sqrt(bonus)) / 320;
            var unrounded = state.Counters.GetValueOrDefault(ManiaCounters.SCORE_V1_UNROUNDED) + delta;
            // Stable displays truncated hit increments, then recomputes its rounded total when play finishes.
            var displayed = next.AccuracyMaximum == plan.MaximumAccuracy ? Math.Round(unrounded)
                : result == ManiaResults.MISS ? state.Score : (int)state.Counters.GetValueOrDefault(ManiaCounters.SCORE_V1_UNROUNDED) + (int)delta;
            if (next.AccuracyMaximum == plan.MaximumAccuracy && displayed == 999999)
                displayed = 1000000;
            return next with { Score = displayed, Bonus = bonus, Counters = state.Counters.SetItem(ManiaCounters.SCORE_V1_UNROUNDED, unrounded) };
        }, p => p.Opportunities.IsEmpty ? 0 : 1000000);
    }

    private static ScoreConfiguration lazerScore(ScorePlan plan)
    {
        var maximumCombo = Enumerable.Range(1, plan.Opportunities.Length).Sum(combo => 300 * comboFactor(combo));
        return new ScoreConfiguration(new ScoreState(), (state, context) =>
        {
            if (context.Event.Result == ManiaResults.COMBO_BREAK)
                return state with
                {
                    Combo = 0,
                    ResultCounts = state.ResultCounts.SetItem(ManiaResults.COMBO_BREAK, state.ResultCounts.GetValueOrDefault(ManiaResults.COMBO_BREAK) + 1),
                };

            if (context.Opportunity == null)
                return state;

            var next = ProfileSupport.Accumulate(state, context, lazer_values);
            var baseCombo = context.Event.Result == ManiaResults.PERFECT ? 300 : lazer_values[context.Event.Result].Score;
            var comboPortion = state.Counters.GetValueOrDefault(ManiaCounters.COMBO_PORTION) + baseCombo * comboFactor(next.Combo);
            var progress = next.AccuracyMaximum / plan.MaximumAccuracy;
            return next with
            {
                Score = Math.Round(150000 * comboPortion / maximumCombo + 850000 * Math.Pow(next.Accuracy, 2 + 2 * next.Accuracy) * progress),
                Counters = state.Counters.SetItem(ManiaCounters.COMBO_PORTION, comboPortion),
            };
        }, p => p.Opportunities.IsEmpty ? 0 : 1000000);
    }

    private static double comboFactor(int combo) => Math.Min(Math.Max(0.5, Math.Log(Math.Max(1, combo), 4)), Math.Log(400, 4));

    private static HealthConfiguration createHealth(double drain, bool stable, double recoveryMultiplier)
    {
        return HealthRules.LatchedGauge(0, 1, 1, context =>
        {
            var endpoint = !stable && (context.Event.Part == NoteParts.HEAD || context.Event.Part == NoteParts.TAIL);
            return context.Event.Result switch
            {
                var id when id == ManiaResults.COMBO_BREAK => 0,
                var id when id == ManiaResults.HOLD_BREAK => 0,
                var id when id == ManiaResults.HOLD_TICK => (0.5 - drain * 0.05) / 200,
                var id when id == ManiaResults.MISS => -(drain + 1) * (endpoint ? 0.00375 : 0.0075),
                var id when id == ManiaResults.MEH => -(drain + 1) * 0.0016,
                var id when id == ManiaResults.OK => 0,
                var id when id == ManiaResults.GOOD => recoveryMultiplier * (0.004 - drain * 0.0004),
                var id when id == ManiaResults.GREAT => recoveryMultiplier * (0.005 - drain * 0.0005),
                var id when id == ManiaResults.PERFECT => recoveryMultiplier * (0.0055 - drain * 0.0005),
                _ => throw new InvalidOperationException($"Undefined mania health result {context.Event.Result}."),
            };
        }, value => value <= 0, value => value > 0);
    }
}
