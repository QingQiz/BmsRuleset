using RhythmEngine.Core;

namespace RhythmEngine.Profiles.Common;

/// <summary>How an endpoint emission contributes to the hold's scored results.</summary>
public enum HoldSettlementKind
{
    /// <summary>Remember the observation's host clock, but do not settle a result yet.</summary>
    Deferred,

    /// <summary>The primary result for this hold, possibly with two timing observations.</summary>
    Main,

    /// <summary>A separately scored endpoint after the primary result.</summary>
    Additional,
}

/// <summary>Timing observations in endpoint order, independent of the emitted score grade and penalty.</summary>
/// <param name="Kind">Whether to defer, settle the hold or settle an additional endpoint.</param>
/// <param name="First">The observed head or tail, including its timing grade and offset in microseconds.</param>
/// <param name="Second">The tail for a two-observation result. Null for a single endpoint.</param>
public readonly record struct HoldSettlement(HoldSettlementKind Kind, NotePartState First, NotePartState? Second = null)
{
    internal static HoldSettlement Independent(NoteSnapshot after, JudgementEvent judgement)
    {
        // A separately scored endpoint uses the transformed grade, not the raw timing-window result.
        var observed = after.Parts.Single(p => p.Part == judgement.Part);
        var part = observed with
        {
            Result = judgement.Result,
            Time = observed.Time ?? judgement.Time,
            Offset = observed.Offset ?? judgement.Offset,
        };
        return new HoldSettlement(part.Part == NoteParts.HEAD ? HoldSettlementKind.Main : HoldSettlementKind.Additional, part);
    }
}
