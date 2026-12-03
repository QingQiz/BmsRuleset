namespace RhythmEngine.Profiles.Mania;

/// <summary>Keys for profile-specific accumulators that survive cloning and reconstruction.</summary>
public static class ManiaCounters
{
    /// <summary>Counter key for the accumulated osu!stable ScoreV1 total in score points before rounding.</summary>
    public const string SCORE_V1_UNROUNDED = "score-v1-unrounded";
    /// <summary>Counter key for the accumulated combo-weighted base points used to compute the osu!lazer standardised score.</summary>
    public const string COMBO_PORTION = "combo-portion";
}
