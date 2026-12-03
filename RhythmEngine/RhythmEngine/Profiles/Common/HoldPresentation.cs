using RhythmEngine.Core;

namespace RhythmEngine.Profiles.Common;

/// <summary>Uses the renderer's unquantised song times in milliseconds and the engine's tail deadline in microseconds.</summary>
/// <param name="Time">Current renderer song time in milliseconds.</param>
/// <param name="StartTime">Charted head time in renderer song-clock milliseconds.</param>
/// <param name="EndTime">Charted tail time in renderer song-clock milliseconds.</param>
/// <param name="Held">Whether any control in the note's lane is held at the sampled time.</param>
/// <param name="TailDeadline">Engine tail deadline as an offset from the charted tail, in microseconds. Zero places the deadline at the tail.</param>
public readonly record struct HoldPresentationContext(double Time, double StartTime, double EndTime, bool Held, long TailDeadline);

/// <summary>Projects one hold's judgement state and renderer context into the profile's drawing state for the supplied time.</summary>
/// <remarks>The host can sample the mapping during rendering, on judgement transitions and when restoring presentation after a seek.</remarks>
/// <param name="kind">Charted kind of hold supported by the profile.</param>
/// <param name="snapshot">Engine state for the same note, including the part states exposed by its rule.</param>
/// <param name="context">Renderer times and lane input state for this sample, with the note rule's tail deadline.</param>
/// <returns>The drawable lifetime, head anchor and hold feedback for this sample.</returns>
public delegate HoldPresentation HoldPresentationMapping(KeyNoteKind kind, NoteSnapshot snapshot, in HoldPresentationContext context);

/// <summary>Profile-owned drawing state for one long note at a sampled time.</summary>
/// <remarks>The default value has no presentation flags enabled and a lifetime end of zero.</remarks>
/// <param name="HeadJudged">Whether the head part has resolved, including a miss.</param>
/// <param name="KeepAlive">Whether to keep the whole drawable visible until the presentation lifetime ends, including when the host applies miss effects.</param>
/// <param name="Retired">Whether to hide and expire the drawable at the sampled time.</param>
/// <param name="ClearBodyOnRetire">Whether retirement clears the body and tail visuals and resets head pinning geometry. False preserves the last geometry for rewind.</param>
/// <param name="LifetimeEnd">Absolute renderer song time in milliseconds at which retained visibility expires.</param>
public readonly record struct HoldPresentation(
    bool HeadJudged,
    bool KeepAlive,
    bool Retired,
    bool ClearBodyOnRetire,
    double LifetimeEnd)
{
    /// <summary>Active profile feedback channels for this sample after any light range restriction. The default is <see cref="HoldFeedback.None"/>.</summary>
    private HoldFeedback feedback { get; init; }

    /// <summary>Whether to anchor the head at its judgement-line position once the charted head time is reached.</summary>
    public bool PinHead => feedback.HasFlag(HoldFeedback.PinHead);

    /// <summary>Whether to advance the active hold-body animation.</summary>
    public bool AnimateBody => feedback.HasFlag(HoldFeedback.AnimateBody);

    /// <summary>Whether the hold's sustained hit light is enabled for this sample.</summary>
    public bool HoldLightActive => feedback.HasFlag(HoldFeedback.HoldLight);

    /// <summary>Whether to draw the body and tail with the dimmed release appearance.</summary>
    public bool ReleasedStyle { get; private init; }

    /// <summary>Whether the host should reset its pinning geometry when the head first resolves.</summary>
    public bool PrepareHeadPin { get; init; }

    /// <summary>Whether the sampled time is at or after the charted head time.</summary>
    public bool HeadReached { get; init; }

    /// <summary>Whether the host's hit effect leaves the drawable visible until the presentation lifetime ends.</summary>
    public bool KeepVisibleAfterHit { get; init; }

    internal HoldPresentation WithHoldFeedback(HoldFeedback effects, bool showReleasedStyle, bool lightInRange = true)
        => this with
        {
            feedback = lightInRange ? effects : effects & ~HoldFeedback.HoldLight,
            ReleasedStyle = showReleasedStyle && !effects.HasFlag(HoldFeedback.BrightBody),
        };
}
