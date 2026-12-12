using System.Collections.Concurrent;
using System.Collections.Immutable;
using RhythmEngine.Core;
using RhythmEngine.Profiles.Common;

namespace RhythmEngine.Profiles.Bms;

/// <summary>Immutable BMS policy, independent of any host mod instances or active game.</summary>
public sealed class BmsJudgementRules
{
    /// <summary>LR2oraja's passive deadline in microseconds, before any duration cap on a hold head.</summary>
    public const long LR2_ORAJA_PASSIVE_DEADLINE = 200_000;

    /// <summary>Shared rule configurations keyed by effective judgement mode and active modifiers.</summary>
    private static readonly ConcurrentDictionary<(BmsJudgementMode, BmsJudgementModifiers), BmsJudgementRules> configurations = new();
    /// <summary>Timing-window multipliers by ascending BMS rank for five-key, seven-key and keyboard modes.</summary>
    private static readonly double[] rank_rates = [0.25, 0.50, 0.75, 1.00, 1.25];
    /// <summary>Timing-window multipliers by ascending BMS rank for PMS.</summary>
    private static readonly double[] pms_rank_rates = [0.33, 0.50, 0.70, 1.00, 1.33];
    /// <summary>Shared timing profiles for the finite set of built-in rank multipliers.</summary>
    private readonly ConcurrentDictionary<double, BmsTimingProfile> rankProfiles = new();
    /// <summary>The effective judgement mode that selects the timing tables.</summary>
    private readonly BmsJudgementMode mode;
    /// <summary>The active client and result-window flags for this configuration.</summary>
    private readonly BmsJudgementModifiers modifiers;

    /// <summary>Whether this configuration uses the LR2oraja timing and settlement policy.</summary>
    internal bool UsesLr2Oraja => modifiers.HasFlag(BmsJudgementModifiers.Lr2oraja);

    private BmsJudgementRules(BmsJudgementMode mode, BmsJudgementModifiers modifiers)
    {
        this.mode = mode;
        this.modifiers = modifiers;
    }

    public static BmsJudgementRules For(BmsJudgementMode mode, BmsJudgementModifiers modifiers = BmsJudgementModifiers.None)
        // LR2oraja has one timing family for all layouts.
        => configurations.GetOrAdd((modifiers.HasFlag(BmsJudgementModifiers.Lr2oraja) ? BmsJudgementMode.SevenKey : mode, modifiers),
            static key => new BmsJudgementRules(key.Item1, key.Item2));

    /// <summary>Maximum lookback from the head for empty POOR in microseconds. Input exactly at that boundary is excluded.</summary>
    public long SearchWindow => UsesLr2Oraja ? 1_000_000 : 500_000;

    /// <summary>Required candidate selection policy for this configuration. Null leaves selection to the caller.</summary>
    public BmsSelection? SelectionOverride => UsesLr2Oraja ? BmsSelection.Combo : null;

    public Func<InputArbitrationContext, ImmutableArray<InputCandidate>> CreateCandidateSelector(Chart chart, BmsSelection selection)
    {
        var effectiveSelection = SelectionOverride ?? selection;
        return context => BmsProfiles.SelectCandidates(context, chart, effectiveSelection);
    }

    /// <summary>Whether BAD counts as an empty judgement while the head or tap remains pending.</summary>
    public bool NonConsumingBad => !UsesLr2Oraja && mode == BmsJudgementMode.Pms;

    /// <summary>The early-release deferral in microseconds for PMS. Zero disables deferral.</summary>
    public long ReleaseGrace => NonConsumingBad ? 200_000 : 0;

    /// <summary>Whether an accepted BAD on a hold head immediately settles its tail.</summary>
    public bool ImmediateBadHead => UsesLr2Oraja;

    /// <summary>Whether empty POOR breaks combo in this configuration.</summary>
    public bool EmptyPoorBreaksCombo => !UsesLr2Oraja && mode is BmsJudgementMode.FiveKey or BmsJudgementMode.Pms;

    public double RateForRank(int rank) => UsesLr2Oraja
        ? rank switch { 0 => .25, 1 => .5, 3 => 1, _ => .75 }
        : (mode == BmsJudgementMode.Pms ? pms_rank_rates : rank_rates)[Math.Clamp(rank, 0, 4)];

    public double RateForExRank(double exRank) => exRank / 100 * RateForRank(2);

    public double ResolveRate(int rank, double? exRank) => exRank is { } value ? RateForExRank(value) : RateForRank(rank);

    public BmsTimingProfile GetProfile(double rate)
    {
        if (!double.IsFinite(rate) || rate < 0) throw new ArgumentOutOfRangeException(nameof(rate));

        // Arbitrary EXRANK values belong to the importing chart, not the lifetime of the process.
        if (rankProfiles.TryGetValue(rate, out var profile))
            return profile;

        var ranks = mode == BmsJudgementMode.Pms ? pms_rank_rates : rank_rates;
        return ranks.Contains(rate) ? rankProfiles.GetOrAdd(rate, createProfile) : createProfile(rate);
    }

    private BmsTimingProfile createProfile(double rate)
    {
        if (UsesLr2Oraja)
            return uniform(lr2Windows(rate, false), lr2Windows(rate, true));

        return mode switch
        {
            BmsJudgementMode.FiveKey => new BmsTimingProfile(this,
                table(false, (-20, 20), (-50, 50), (-100, 100), (-150, 150), (-150, 500)),
                table(false, (-30, 30), (-60, 60), (-110, 110), (-160, 160), (-160, 500)),
                table(true, (-120, 120), (-150, 150), (-200, 200), (-250, 250)),
                table(true, (-130, 130), (-160, 160), (-110, 110), (-260, 260))),
            BmsJudgementMode.SevenKey => new BmsTimingProfile(this,
                table(false, (-20, 20), (-60, 60), (-150, 150), (-280, 220), (-150, 500)),
                table(false, (-30, 30), (-70, 70), (-160, 160), (-290, 230), (-160, 500)),
                table(true, (-120, 120), (-160, 160), (-200, 200), (-280, 220)),
                table(true, (-130, 130), (-170, 170), (-210, 210), (-290, 230))),
            BmsJudgementMode.Pms => uniform(
                table(false, (-20, 20), (-50, 50), (-117, 117), (-183, 183), (-175, 500)),
                table(true, (-120, 120), (-150, 150), (-217, 217), (-283, 283))),
            BmsJudgementMode.Keyboard => uniform(
                table(false, (-30, 30), (-90, 90), (-200, 200), (-320, 240), (-200, 650)),
                table(true, (-160, 25), (-200, 75), (-260, 140), (-320, 240))),
            _ => throw new ArgumentOutOfRangeException(nameof(mode)),
        };

        BmsTimingProfile uniform(BmsTimingDefinition head, BmsTimingDefinition tail) => new(this, head, head, tail, tail);

        BmsTimingDefinition table(bool tail, params ReadOnlySpan<(double Slow, double Fast)> rows)
        {
            ReadOnlySpan<ResultId> results = [BmsResults.PGREAT, BmsResults.GREAT, BmsResults.GOOD, BmsResults.BAD, BmsResults.EMPTY_POOR];
            var entries = ImmutableArray.CreateBuilder<TimingWindow>(rows.Length);

            for (var i = 0; i < rows.Length; i++)
            {
                var fixedWindow = i == 4 || (mode == BmsJudgementMode.Pms && i is 0 or 3);
                // beatoraja truncates in integral microseconds after multiplying by RANK.
                var early = (long)Math.Truncate(-rows[i].Fast * 1000 * (fixedWindow ? 1 : rate));
                var late = (long)Math.Truncate(-rows[i].Slow * 1000 * (fixedWindow ? 1 : rate));

                if (mode == BmsJudgementMode.Pms && i is 1 or 2)
                {
                    early = Math.Clamp(early, (long)(-rows[3].Fast * 1000), (long)(-rows[0].Fast * 1000));
                    late = Math.Clamp(late, (long)(-rows[0].Slow * 1000), (long)(-rows[3].Slow * 1000));
                }

                entries.Add(new TimingWindow(results[i], early, late));
            }

            // Preserve nested windows, including the unusual five-key long-scratch GOOD row.
            for (var i = 0; i < 3; i++)
            {
                var early = Math.Max(entries[i].Early, entries[3].Early);
                var late = Math.Min(entries[i].Late, entries[3].Late);

                if (i > 0)
                {
                    early = Math.Min(early, entries[i - 1].Early);
                    late = Math.Max(late, entries[i - 1].Late);
                }

                entries[i] = entries[i] with { Early = early, Late = late };
            }

            if (!tail && entries[4].Early <= -SearchWindow) entries[4] = entries[4] with { Early = -SearchWindow, IncludeEarly = false };
            return constrain(entries, entries[3].Late);
        }
    }

    private BmsTimingDefinition lr2Windows(double rate, bool tail)
    {
        var perfect = interpolate(rate, [0, 8, 15, 18, 21]);
        var great = interpolate(rate, [0, 24, 30, 40, 60]);
        var good = interpolate(rate, [0, 40, 60, 100, 120]);
        if (tail) perfect = great = good;
        var rows = ImmutableArray.CreateBuilder<TimingWindow>(tail ? 4 : 5);
        rows.Add(new TimingWindow(BmsResults.PGREAT, -perfect, perfect));
        rows.Add(new TimingWindow(BmsResults.GREAT, -great, great));
        rows.Add(new TimingWindow(BmsResults.GOOD, -good, good));
        rows.Add(new TimingWindow(BmsResults.BAD, -LR2_ORAJA_PASSIVE_DEADLINE, LR2_ORAJA_PASSIVE_DEADLINE));
        if (!tail) rows.Add(new TimingWindow(BmsResults.EMPTY_POOR, -SearchWindow, 0, IncludeEarly: false));
        return constrain(rows, LR2_ORAJA_PASSIVE_DEADLINE, tail ? null : good);
    }

    private BmsTimingDefinition constrain(ImmutableArray<TimingWindow>.Builder windows, long deadline, long? longNoteDeadline = null)
    {
        for (var i = windows.Count - 1; i >= 0; i--)
        {
            if (!AllowsGrade(windows[i].Result))
                windows.RemoveAt(i);
        }

        return new BmsTimingDefinition(new TimingWindows(windows.DrainToImmutable()), deadline, longNoteDeadline);
    }

    internal bool AllowsGrade(ResultId grade)
        => !(modifiers.HasFlag(BmsJudgementModifiers.NoBad) && grade == BmsResults.BAD)
           && !((modifiers & (BmsJudgementModifiers.NoGood | BmsJudgementModifiers.NoGreat)) != 0 && grade == BmsResults.GOOD)
           && !(modifiers.HasFlag(BmsJudgementModifiers.NoGreat) && grade == BmsResults.GREAT);

    private static long interpolate(double rate, ReadOnlySpan<double> values)
    {
        if (rate >= 1) return (long)Math.Min(LR2_ORAJA_PASSIVE_DEADLINE, Math.Truncate(values[4] * rate * 1000));

        var index = (int)(rate * 4);
        return (long)Math.Truncate((values[index] + (values[index + 1] - values[index]) * (rate * 4 - index)) * 1000);
    }
}

/// <summary>Endpoint timing tables and rule construction policy for a resolved judgement rate.</summary>
/// <param name="rules">The profile-wide settlement options for building note rules.</param>
/// <param name="normal">Timing definition for key taps and key hold heads.</param>
/// <param name="scratch">Timing definition for directional scratch taps and hold heads.</param>
/// <param name="longNoteTail">Timing definition for key hold tails.</param>
/// <param name="longScratchTail">Timing definition for directional scratch hold tails.</param>
public sealed class BmsTimingProfile(
    BmsJudgementRules rules,
    BmsTimingDefinition normal,
    BmsTimingDefinition scratch,
    BmsTimingDefinition longNoteTail,
    BmsTimingDefinition longScratchTail)
{
    /// <summary>Reusable rules keyed by note kind and whether the note uses a directional control.</summary>
    private readonly ConcurrentDictionary<(KeyNoteKind, bool), INoteRule> noteRules = new();

    public BmsTimingDefinition GetTiming(bool directional, bool tail)
        => tail ? directional ? longScratchTail : longNoteTail : directional ? scratch : normal;

    public INoteRule CreateRule(KeyNote note)
    {
        var head = GetTiming(note.Directional, false);
        var deadline = note.Kind == KeyNoteKind.Hold ? head.LongNoteHeadDeadline ?? head.PassiveDeadline : head.PassiveDeadline;

        // Chart-specific short LN durations must not accumulate in the shared profile cache.
        if (note.Kind == KeyNoteKind.Hold && head.LongNoteHeadDeadline != null && note.EndTime - note.StartTime < deadline)
            return createRule(note.EndTime - note.StartTime);

        var key = (note.Kind, note.Directional);
        return noteRules.TryGetValue(key, out var rule) ? rule : noteRules.GetOrAdd(key, createRule(deadline));

        INoteRule createRule(long headDeadline) => BmsProfiles.CreateRule(note, head.Windows,
            GetTiming(note.Directional, true).Windows, new BmsRuleOptions(ImmediateBadHead: rules.ImmediateBadHead,
                NonConsumingBad: rules.NonConsumingBad, HeadDeadline: headDeadline, TailDeadline: head.PassiveDeadline,
                ReleaseGrace: rules.ReleaseGrace, MineOrder: TimerOrder.AfterInput, PassiveOrder: TimerOrder.AfterInput));
    }
}
