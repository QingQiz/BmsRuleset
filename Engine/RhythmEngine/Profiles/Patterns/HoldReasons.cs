using RhythmEngine.Core;

namespace RhythmEngine.Profiles.Patterns;

/// <summary>Public hold transition reasons, allowing hosts to interpret snapshots without accessing hold state.</summary>
public static class HoldReasons
{
    /// <summary>Tail settlement triggered by an accepted release or host end, or by an opposite-control press.</summary>
    public static readonly ReasonId RELEASE = new("Release");
    /// <summary>Tail settlement triggered at the configured automatic settlement time.</summary>
    public static readonly ReasonId AUTOMATIC = new("Automatic");
    /// <summary>Tail settlement after the passive tail deadline expired.</summary>
    public static readonly ReasonId TIMEOUT = new("Timeout");
    /// <summary>A hold interruption recorded on the body or an interruption that settled the tail.</summary>
    public static readonly ReasonId DROP = new("Drop");
    /// <summary>Tail settlement caused by the head expiring.</summary>
    public static readonly ReasonId MISSED_HEAD = new("MissedHead");
    /// <summary>Tail settlement caused by a terminal head judgement.</summary>
    public static readonly ReasonId HEAD = new("Head");

    /// <summary>The host ended the interaction; this is distinct from how its tail was judged.</summary>
    public static readonly ReasonId HOST_END = new("End");

    internal static ReasonId FromResolution(HoldResolution resolution) => resolution switch
    {
        HoldResolution.Release => RELEASE,
        HoldResolution.Automatic => AUTOMATIC,
        HoldResolution.Timeout => TIMEOUT,
        HoldResolution.Drop => DROP,
        HoldResolution.MissedHead => MISSED_HEAD,
        HoldResolution.Head => HEAD,
        _ => throw new ArgumentOutOfRangeException(nameof(resolution)),
    };
}
