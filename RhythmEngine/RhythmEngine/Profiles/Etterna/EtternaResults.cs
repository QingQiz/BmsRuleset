using RhythmEngine.Core;

namespace RhythmEngine.Profiles.Etterna;

/// <summary>Result identities emitted and consumed by the Etterna profiles; ordering and scoring remain configured.</summary>
public static class EtternaResults
{
    /// <summary>The tightest hit tier for taps, lifts, and hold or roll heads. Its default window extends 22.5 milliseconds on either side.</summary>
    public static readonly ResultId W1 = new("w1");

    /// <summary>The second hit tier. Its default window extends 45 milliseconds on either side.</summary>
    public static readonly ResultId W2 = new("w2");

    /// <summary>The third hit tier. Its default window extends 90 milliseconds on either side.</summary>
    public static readonly ResultId W3 = new("w3");

    /// <summary>The fourth hit tier. Its default window extends 135 milliseconds on either side.</summary>
    public static readonly ResultId W4 = new("w4");

    /// <summary>The widest hit tier. Its window always extends 180 milliseconds on either side.</summary>
    public static readonly ResultId W5 = new("w5");

    /// <summary>The result for a tap, lift, or long-note head whose hit window expired without a hit.</summary>
    public static readonly ResultId MISS = new("miss");

    /// <summary>The tail result for a hold or roll sustained through its end, including any remaining grace period.</summary>
    public static readonly ResultId HELD = new("held");

    /// <summary>The tail result for a hold or roll that was started successfully and then dropped.</summary>
    public static readonly ResultId LET_GO = new("let-go");

    /// <summary>The tail result when the head of a hold or roll was missed.</summary>
    public static readonly ResultId MISSED_HOLD = new("missed-hold");

    /// <summary>A mine triggered by a press in its hit window or by a held lane at the mine's time.</summary>
    public static readonly ResultId MINE_HIT = new("mine-hit");

    /// <summary>A mine that expires without triggering.</summary>
    public static readonly ResultId MINE_AVOIDED = new("mine-avoided");
}
