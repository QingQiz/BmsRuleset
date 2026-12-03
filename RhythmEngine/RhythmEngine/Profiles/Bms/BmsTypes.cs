using System.Collections.Immutable;
using RhythmEngine.Core;

namespace RhythmEngine.Profiles.Bms;

/// <summary>BMS RANK timing difficulty, ordered from strictest to most lenient; each client profile supplies its own window tables.</summary>
public enum BmsRank
{
    /// <summary>The strictest rank, using the profile's narrowest timing windows.</summary>
    VeryHard,

    /// <summary>A strict rank with narrower timing windows than Normal.</summary>
    Hard,

    /// <summary>The standard rank and the default in BmsOptions.</summary>
    Normal,

    /// <summary>A lenient rank with wider timing windows than Normal.</summary>
    Easy,

    /// <summary>The most lenient beatoraja rank. LR2oraja uses Normal timing for this value, and LR2 beta3 accepts ranks through Easy.</summary>
    VeryEasy,
}

/// <summary>Selects BMS initial health, judgement deltas, failure conditions and the final clear requirement.</summary>
/// <remarks>Gauge families supply the starting health, clear thresholds and deltas. Recovery gauges check final health. Survival gauges fail at zero or below their configured failure threshold.</remarks>
public enum BmsGauge
{
    /// <summary>An assisted recovery gauge with the lowest final clear threshold in its gauge family.</summary>
    AssistEasy,

    /// <summary>A recovery gauge with gentler judgement deltas than Normal and the same final clear threshold.</summary>
    Easy,

    /// <summary>The standard recovery gauge, with a floor of 2% and a family-specific final clear threshold.</summary>
    Normal,

    /// <summary>A survival gauge starting at 100%, with recovery and low-health damage reduction configured by its gauge family.</summary>
    Hard,

    /// <summary>A stricter survival gauge starting at 100%, with larger base BAD and POOR damage than Hard and no low-health damage reduction.</summary>
    ExHard,

    /// <summary>A survival gauge where BAD or POOR removes 100% health and empty POOR uses a separate delta.</summary>
    Hazard,

    /// <summary>A grade or course survival gauge starting at 100%, with its own judgement deltas and family-specific low-health damage reduction.</summary>
    Grade,

    /// <summary>A harder grade gauge with stricter deltas than Grade; low-health damage reduction depends on the client profile.</summary>
    GradeHard,

    /// <summary>The strictest grade gauge, with its own recovery, damage and low-health rules for each family.</summary>
    GradeExHard,
}

/// <summary>Selects a target when one input can judge multiple notes, without changing their individual timing windows.</summary>
/// <remarks>Active hold interactions take priority. Playable targets precede empty POOR targets, and shared-input candidates are dispatched separately.</remarks>
public enum BmsSelection
{
    /// <summary>Scans in time order, replacing a candidate past its late GOOD boundary when a later candidate has reached its early GOOD boundary.</summary>
    Combo,

    /// <summary>Selects the smallest absolute timing error; ties retain the earlier note, then the lower chart index.</summary>
    Nearest,

    /// <summary>Keeps the earliest playable candidate, breaking time ties by chart index, without skipping ahead for a better judgement.</summary>
    Oldest,

    /// <summary>Scans like Combo but uses GREAT boundaries to decide whether a later note should receive the input.</summary>
    Score,
}

/// <summary>Settings for the standalone beatoraja BMS profile.</summary>
/// <param name="Rank">The chart's timing rank. Defaults to <see cref="BmsRank.Normal"/>.</param>
/// <param name="Gauge">The gauge type. Defaults to <see cref="BmsGauge.Normal"/>.</param>
/// <param name="Total">The positive BMS TOTAL value in gauge percentage points, before distribution across scoring opportunities. Defaults to 260.</param>
/// <param name="Selection">The input arbitration policy when several notes qualify. Defaults to <see cref="BmsSelection.Combo"/>.</param>
public sealed record BmsOptions(
    BmsRank Rank = BmsRank.Normal,
    BmsGauge Gauge = BmsGauge.Normal,
    double Total = 260,
    BmsSelection Selection = BmsSelection.Combo);

public enum BmsJudgementMode
{
    /// <summary>Five-key BMS timing tables for keys and scratch.</summary>
    FiveKey,
    /// <summary>Seven-key BMS timing tables for keys and scratch.</summary>
    SevenKey,
    /// <summary>PMS timing tables and non-consuming BAD policy.</summary>
    Pms,
    /// <summary>Keyboard timing tables, also used by the host for generic layouts.</summary>
    Keyboard,
}

[Flags]
public enum BmsJudgementModifiers
{
    /// <summary>The layout's base timing rules with all timing results enabled.</summary>
    None = 0,
    /// <summary>LR2oraja timing and settlement rules shared across layouts.</summary>
    Lr2oraja = 1,
    /// <summary>Removes the BAD hit windows while retaining the passive deadlines.</summary>
    NoBad = 2,
    /// <summary>Removes the GOOD hit windows.</summary>
    NoGood = 4,
    /// <summary>Removes both GREAT and GOOD hit windows.</summary>
    NoGreat = 8,
}

/// <summary>A timing definition shared by execution, previews and framework adapters. All times are microseconds.</summary>
/// <param name="windows">Initial <see cref="Windows"/> for the endpoint.</param>
/// <param name="passiveDeadline">Initial <see cref="PassiveDeadline"/> for the endpoint.</param>
/// <param name="longNoteHeadDeadline">Optional <see cref="LongNoteHeadDeadline"/> for aggregate holds.</param>
public sealed class BmsTimingDefinition(TimingWindows windows, long passiveDeadline, long? longNoteHeadDeadline = null)
{
    /// <summary>Available judgement windows for signed offsets from the applicable note endpoint in microseconds.</summary>
    public TimingWindows Windows { get; } = windows;

    // Removing a hit result does not remove its passive timeout.
    /// <summary>The base late judgement deadline relative to the endpoint in microseconds, including when a result window is disabled.</summary>
    public long PassiveDeadline { get; } = passiveDeadline;

    /// <summary>Optional late head deadline for aggregate LNs in microseconds, capped by the note duration when the rule is built. Null uses the base passive deadline.</summary>
    public long? LongNoteHeadDeadline { get; } = longNoteHeadDeadline;

    public TimingWindow? WindowFor(ResultId result)
    {
        foreach (var window in Windows.Entries)
        {
            if (window.Result == result) return window;
        }

        return null;
    }
}

/// <summary>Normalized per-object policy after chart and mod configuration.</summary>
/// <param name="ImmediateBadHead">Whether an accepted BAD head also settles the tail immediately. Defaults to false.</param>
/// <param name="NonConsumingBad">Whether BAD is emitted as an empty judgement while the note remains pending. Defaults to false.</param>
/// <param name="HeadDeadline">Optional late head deadline in microseconds from the chart head. Null uses the late edge of the BAD window.</param>
/// <param name="TailDeadline">Optional late tail deadline in microseconds from the chart tail. Null uses the late edge of the last tail window.</param>
/// <param name="ReleaseGrace">Time in microseconds for a regrab after an early release that is BAD or outside the tail windows. Zero disables deferral.</param>
/// <param name="MineOrder">The mine timer's ordering against same-time input. Defaults to <see cref="TimerOrder.AfterInputState"/>.</param>
/// <param name="PassiveOrder">Ordering for passive note expiry against same-time input. Defaults to <see cref="TimerOrder.BeforeInput"/>.</param>
public sealed record BmsRuleOptions(
    bool ImmediateBadHead = false,
    bool NonConsumingBad = false,
    long? HeadDeadline = null,
    long? TailDeadline = null,
    long ReleaseGrace = 0,
    TimerOrder MineOrder = TimerOrder.AfterInputState,
    TimerOrder PassiveOrder = TimerOrder.BeforeInput);

public enum BmsGaugeAlgorithm
{
    /// <summary>Sets per-note recovery from chart TOTAL divided by the note count and multiplied by the result's gain weight.</summary>
    Total,
    /// <summary>Scales recovery by a cap derived from chart TOTAL and note count.</summary>
    LimitIncrement,
    /// <summary>Scales negative deltas from chart TOTAL and note count while applying recovery directly.</summary>
    ModifyDamage,
    /// <summary>Uses the configured base deltas directly, with any applicable low-health damage rule.</summary>
    Fixed,
}

public enum BmsGaugeProfileFamily
{
    /// <summary>The five-key BMS gauge tables.</summary>
    FiveKeys,
    /// <summary>The seven-key BMS gauge tables.</summary>
    SevenKeys,
    /// <summary>The PMS gauge tables.</summary>
    Pms,
    /// <summary>The keyboard gauge tables, also used by the host for generic layouts.</summary>
    Keyboard,
    /// <summary>The LR2 gauge tables used as the basis for LR2oraja and as a course gauge family.</summary>
    Lr2,
}

/// <summary>A damage multiplier for the low-health range of a gauge.</summary>
/// <param name="HealthThreshold">The exclusive upper bound on current health in normalized gauge units, where 1 is 100%.</param>
/// <param name="DamageMultiplier">The dimensionless factor applied to negative judgement deltas in this range.</param>
public readonly record struct BmsGaugeGutsRule(
    double HealthThreshold,
    double DamageMultiplier
);

/// <summary>Gauge parameters in normalized health units, where 1 is 100%.</summary>
/// <param name="Algorithm">The chart-dependent calculation for the base judgement deltas.</param>
/// <param name="InitialHealth">The gauge value at the beginning of an attempt.</param>
/// <param name="MaxHealth">The upper clamp for the gauge. Some families allow values above 1.</param>
/// <param name="ClearThreshold">The inclusive minimum final health required to clear with a surviving gauge.</param>
/// <param name="PerfectGain">PGREAT recovery weight for a TOTAL gauge or the base health gain for a survival gauge.</param>
/// <param name="GreatGain">GREAT recovery weight for a TOTAL gauge or the base health gain for a survival gauge.</param>
/// <param name="GoodGain">GOOD recovery weight for a TOTAL gauge or the base health gain for a survival gauge.</param>
/// <param name="BadDelta">The base health change for BAD before damage scaling.</param>
/// <param name="PoorDelta">The base health change for POOR before damage scaling.</param>
/// <param name="EmptyPoorDelta">The base health change for empty POOR before damage scaling.</param>
/// <param name="GutsRules">Low-health damage rules in precedence order. The first matching rule applies and an empty array leaves damage unchanged.</param>
public sealed record BmsGaugeProfile(
    BmsGaugeAlgorithm Algorithm,
    double InitialHealth,
    double MaxHealth,
    double ClearThreshold,
    double PerfectGain,
    double GreatGain,
    double GoodGain,
    double BadDelta,
    double PoorDelta,
    double EmptyPoorDelta,
    ImmutableArray<BmsGaugeGutsRule> GutsRules
)
{
    /// <summary>Optional calculation of chart TOTAL in percentage points from the full note count. Null uses the gauge family's formula.</summary>
    public Func<int, double>? DefaultTotal { get; init; }

    /// <summary>Optional damage multiplier calculation for <see cref="BmsGaugeAlgorithm.ModifyDamage"/> from chart TOTAL in percentage points and note count. Null uses the standard calculation.</summary>
    public Func<double, int, double>? DamageScale { get; init; }

    /// <summary>Additional threshold below which the gauge fails, in normalized gauge units. Zero is the default and always counts as failure.</summary>
    public double FailureThreshold { get; init; }

    public bool IsFailed(double health) => health <= 0 || health < FailureThreshold;

    public bool IsCleared(HealthState health) => !health.HasFailed && health.Value >= ClearThreshold;

    /// <summary>The lower clamp in normalized gauge units, 0.02 for a TOTAL gauge and zero for other gauges.</summary>
    public double MinHealth => Algorithm == BmsGaugeAlgorithm.Total ? 0.02 : 0;
}

/// <summary>The four gauges in LR2 beta3 100201, preserving its two-point health quantisation and distinct damage calculations.</summary>
public enum Lr2Beta3Gauge
{
    /// <summary>The standard recovery gauge, starting at 20 with a floor of 2 and a final clear threshold of 80.</summary>
    Normal,

    /// <summary>A survival gauge starting at 100 and failing below 2; damage depends on TOTAL and note count, with a reduction at low health.</summary>
    Hard,

    /// <summary>A BAD or POOR depletes the gauge; successful judgements do not recover health and empty POOR causes no damage.</summary>
    Hazard,

    /// <summary>A recovery gauge with Normal's initial value, floor and clear threshold, but more recovery and less damage.</summary>
    Easy,
}

/// <summary>Settings for the standalone LR2 beta3 profile.</summary>
/// <param name="Rank">The chart's timing rank from VeryHard through Easy. Defaults to <see cref="BmsRank.Normal"/>.</param>
/// <param name="Gauge">The gauge type. Defaults to <see cref="Lr2Beta3Gauge.Normal"/>.</param>
/// <param name="Total">The positive integer chart TOTAL in gauge percentage points. Defaults to <see cref="Lr2Beta3Options.DEFAULT_TOTAL"/>.</param>
public sealed record Lr2Beta3Options(BmsRank Rank = BmsRank.Normal, Lr2Beta3Gauge Gauge = Lr2Beta3Gauge.Normal, int Total = Lr2Beta3Options.DEFAULT_TOTAL)
{
    /// <summary>The default chart TOTAL in gauge percentage points.</summary>
    public const int DEFAULT_TOTAL = 260;
}

/// <summary>Result identities emitted and consumed by the Bms profiles; ordering and scoring remain configured.</summary>
public static class BmsResults
{
    /// <summary>Perfect GREAT, the highest BMS timing judgement.</summary>
    public static readonly ResultId PGREAT = new("pgreat");
    /// <summary>GREAT, the timing judgement immediately below PGREAT.</summary>
    public static readonly ResultId GREAT = new("great");
    /// <summary>GOOD, the lowest BMS timing judgement that increments combo on a scoring note.</summary>
    public static readonly ResultId GOOD = new("good");
    /// <summary>BAD, a poor-timing or interrupted-hold judgement that can also be emitted on empty input in PMS.</summary>
    public static readonly ResultId BAD = new("bad");
    /// <summary>POOR, the judgement for an expired note or a failed charge or sustain tail.</summary>
    public static readonly ResultId POOR = new("poor");
    /// <summary>Empty POOR, an input penalty emitted without settling a scoring opportunity.</summary>
    public static readonly ResultId EMPTY_POOR = new("empty-poor");
    /// <summary>A triggered mine that applies chart-defined damage.</summary>
    public static readonly ResultId MINE_HIT = new("mine-hit");
    /// <summary>A mine that expired without being triggered.</summary>
    public static readonly ResultId MINE_AVOIDED = new("mine-avoided");
    /// <summary>A sustained body crossed the positive held-time threshold and awards gauge recovery.</summary>
    public static readonly ResultId SUSTAIN_GAIN = new("sustain-gain");
    /// <summary>A sustained body crossed the negative held-time threshold and applies gauge damage.</summary>
    public static readonly ResultId SUSTAIN_LOSS = new("sustain-loss");
}
