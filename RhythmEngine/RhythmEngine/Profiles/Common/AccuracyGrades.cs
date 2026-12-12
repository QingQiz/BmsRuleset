using RhythmEngine.Core;

namespace RhythmEngine.Profiles.Common;

/// <summary>Accuracy grade assigned by a profile's grading policy.</summary>
public enum ScoreGrade
{
    /// <summary>The lowest grade, used below the C cutoff.</summary>
    D,
    /// <summary>The grade awarded when the C cutoff is met and no higher grade qualifies.</summary>
    C,
    /// <summary>The grade awarded when the B cutoff is met and no higher grade qualifies.</summary>
    B,
    /// <summary>The grade awarded when the A cutoff is met and no higher grade qualifies.</summary>
    A,
    /// <summary>The highest threshold grade below Perfect.</summary>
    S,
    /// <summary>The top grade, awarded when the profile's perfect-grade criteria are met.</summary>
    Perfect,
}

/// <summary>Inclusive accuracy thresholds from 0 to 1.</summary>
/// <param name="S">Minimum accuracy fraction for grade S.</param>
/// <param name="A">Minimum accuracy fraction for grade A.</param>
/// <param name="B">Minimum accuracy fraction for grade B.</param>
/// <param name="C">Minimum accuracy fraction for grade C.</param>
public sealed record AccuracyGrades(double S, double A, double B, double C)
{
    /// <summary>Top-grade condition; by default the judged accuracy must reach one.</summary>
    public Func<AccuracyGrades, double, IReadOnlyDictionary<ResultId, int>, bool>? IsPerfect { get; init; }

    public ScoreGrade GradeFor(double accuracy, IReadOnlyDictionary<ResultId, int> counts) => accuracy switch
    {
        _ when IsPerfect?.Invoke(this, accuracy, counts) ?? accuracy >= 1 => ScoreGrade.Perfect,
        _ when accuracy >= S => ScoreGrade.S,
        _ when accuracy >= A => ScoreGrade.A,
        _ when accuracy >= B => ScoreGrade.B,
        _ when accuracy >= C => ScoreGrade.C,
        _ => ScoreGrade.D,
    };

    public double CutoffFor(ScoreGrade grade) => grade switch
    {
        ScoreGrade.Perfect => 1,
        ScoreGrade.S => S,
        ScoreGrade.A => A,
        ScoreGrade.B => B,
        ScoreGrade.C => C,
        ScoreGrade.D => 0,
        _ => throw new ArgumentOutOfRangeException(nameof(grade)),
    };
}
