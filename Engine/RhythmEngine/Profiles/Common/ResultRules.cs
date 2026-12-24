using System.Collections.Immutable;
using RhythmEngine.Core;

namespace RhythmEngine.Profiles.Common;

/// <summary>Best distinction earned on a cleared play. Failure is determined separately by the health rules.</summary>
public enum ClearAchievement
{
    /// <summary>No additional distinction.</summary>
    Clear,

    /// <summary>The profile's full-combo criteria were met.</summary>
    FullCombo,

    /// <summary>Only the two best grades were earned on a qualifying full combo.</summary>
    Perfect,

    /// <summary>Only the best grade was earned on a qualifying full combo.</summary>
    Max,
}

/// <summary>Facts available both at the end of a session and from a stored result.</summary>
/// <param name="Counts">Occurrences by result identity, including tracked auxiliary events.</param>
/// <param name="PeakCombo">Highest displayed combo reached during play.</param>
/// <param name="MaximumCombo">Chart's theoretical displayed combo, or zero if absent from a historical result.</param>
public readonly record struct ClearStatistics(IReadOnlyDictionary<ResultId, int> Counts, int PeakCombo, int MaximumCombo)
{
    public bool Has(ResultId result) => Counts.GetValueOrDefault(result) > 0;
}

/// <summary>Chart-independent result semantics, also usable without loading the original chart.</summary>
/// <param name="Values">Base score, accuracy and combo effects of scored grades.</param>
/// <param name="Grades">Accuracy thresholds and any special criteria for the highest grade.</param>
/// <param name="AchievementFor">Evaluates a successful play using the profile's own combo and result semantics.</param>
public sealed record ResultRules(
    ImmutableDictionary<ResultId, ResultValue> Values,
    AccuracyGrades Grades,
    Func<ClearStatistics, ClearAchievement> AchievementFor);
