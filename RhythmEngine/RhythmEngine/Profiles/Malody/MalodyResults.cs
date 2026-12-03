using RhythmEngine.Core;

namespace RhythmEngine.Profiles.Malody;

/// <summary>Result identities emitted and consumed by the Malody profiles; ordering and scoring remain configured.</summary>
public static class MalodyResults
{
    /// <summary>The highest Malody judgement grade.</summary>
    public static readonly ResultId BEST = new("best");
    /// <summary>The judgement grade immediately below Best.</summary>
    public static readonly ResultId COOL = new("cool");
    /// <summary>The lowest successful judgement grade.</summary>
    public static readonly ResultId GOOD = new("good");
    /// <summary>The unsuccessful judgement grade for notes or endpoints.</summary>
    public static readonly ResultId MISS = new("miss");
    /// <summary>A hold-body release judged as a drop, which resets combo and reduces the score bonus.</summary>
    public static readonly ResultId HOLD_DROP = new("hold-drop");
    /// <summary>A hold-body tick that adds one combo.</summary>
    public static readonly ResultId HOLD_TICK = new("hold-tick");
    /// <summary>An additional V 6.7.22 hit inside the critical window that increments the critical counter.</summary>
    public static readonly ResultId CRITICAL = new(MalodyCounters.CRITICAL);
}
