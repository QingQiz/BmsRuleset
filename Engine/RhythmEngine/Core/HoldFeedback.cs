namespace RhythmEngine.Core;

/// <summary>Independent presentation effects for a long note.</summary>
[Flags]
public enum HoldFeedback
{
    /// <summary>No hold feedback channels are active.</summary>
    None = 0,

    /// <summary>Use the active, undimmed appearance for the body.</summary>
    BrightBody = 1,

    /// <summary>Anchor the head at the judgement line once it reaches the line.</summary>
    PinHead = 2,

    /// <summary>Play the body animation associated with an active hold.</summary>
    AnimateBody = 4,

    /// <summary>Enable the lane's sustained hit light for this hold.</summary>
    HoldLight = 8,

    /// <summary>Enable the bright body, head anchor, body animation and hold light together.</summary>
    All = BrightBody | PinHead | AnimateBody | HoldLight,
}

/// <summary>Independent feedback channels before, during and after a hold interruption.</summary>
/// <param name="Held">Channels to enable while the note is held with an uninterrupted body.</param>
/// <param name="Released">Channels to enable while the note is outside its active hold state.</param>
/// <param name="Recovered">Channels to enable after a broken body has been reactivated.</param>
public readonly record struct HoldFeedbackPolicy(HoldFeedback Held, HoldFeedback Released, HoldFeedback Recovered)
{
    public HoldFeedback Resolve(bool held, bool interrupted) => !held ? Released : interrupted ? Recovered : Held;
}
