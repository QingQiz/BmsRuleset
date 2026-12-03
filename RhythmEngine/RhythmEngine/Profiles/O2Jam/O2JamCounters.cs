namespace RhythmEngine.Profiles.O2Jam;

/// <summary>Keys for profile-specific accumulators that survive cloning and reconstruction.</summary>
/// <remarks>An absent counter starts at zero.</remarks>
public static class O2JamCounters
{
    /// <summary>Stored pills available to upgrade a BAD to GOOD in Open2Jam or to COOL in 3.38. At most five pills can be stored.</summary>
    public const string PILLS = "pills";

    /// <summary>COOL credits accumulated toward the next pill. Open2Jam counts final judgements and 3.38 counts original judgements. Earning a pill consumes 15 credits.</summary>
    public const string COOL_STREAK = "cool-streak";

    /// <summary>Current JAM level used to compute score bonuses. A final BAD or MISS resets it.</summary>
    public const string JAM = "jam";

    /// <summary>Progress units toward the next JAM level. COOL adds two units and GOOD adds one. Open2Jam resets progress at each new level, while 3.38 keeps accumulating it within the chain.</summary>
    public const string JAM_PROGRESS = "jam-progress";

    /// <summary>The 3.38 count of consecutive final COOL and GOOD judgements. The displayed combo is one less, with a minimum of zero.</summary>
    public const string CHAIN = "chain";
}
