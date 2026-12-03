namespace RhythmEngine.Profiles.Malody;

/// <summary>Keys for profile-specific accumulators that survive cloning and reconstruction.</summary>
public static class MalodyCounters
{
    /// <summary>Counter key for the number of Malody V 6.7.22 critical hits.</summary>
    public const string CRITICAL = "critical";
    /// <summary>Counter key for the accumulated Malody V score in points before flooring to the displayed integer.</summary>
    public const string MALODY_RAW_SCORE = "malody-raw-score";
    /// <summary>Counter key for the accumulated Classic score in fixed units of one ten-thousandth of a score point.</summary>
    public const string MALODY_SCORE_UNITS = "malody-score-units";
}
