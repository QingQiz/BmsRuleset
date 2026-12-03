using RhythmEngine.Core;
using RhythmEngine.Profiles.Common;
using RhythmEngine.Profiles.Patterns;

namespace RhythmEngine.Profiles.Bms;

public static partial class BmsProfiles
{
    /// <summary>Feedback channels for ordinary and charge holds in held, released and regrabbed states.</summary>
    private static readonly HoldFeedbackPolicy hold_feedback = new(HoldFeedback.All, HoldFeedback.None, HoldFeedback.AnimateBody | HoldFeedback.HoldLight);
    /// <summary>Feedback channels for sustained holds, restoring full feedback on a regrab.</summary>
    private static readonly HoldFeedbackPolicy sustain_feedback = hold_feedback with { Recovered = HoldFeedback.All };

    public static HoldPresentation BeatorajaHoldPresentation(KeyNoteKind kind, NoteSnapshot snapshot, in HoldPresentationContext context)
        => presentHold(kind, snapshot, context, pinUntilTail: true);

    public static HoldPresentation Lr2HoldPresentation(KeyNoteKind kind, NoteSnapshot snapshot, in HoldPresentationContext context)
        => presentHold(kind, snapshot, context, pinUntilTail: false);

    private static HoldPresentation presentHold(KeyNoteKind kind, NoteSnapshot snapshot, in HoldPresentationContext context, bool pinUntilTail)
    {
        var head = snapshot.Parts.Single(part => part.Part == NoteParts.HEAD);
        var tail = snapshot.Parts.Single(part => part.Part == NoteParts.TAIL);
        var body = snapshot.Parts.Single(part => part.Part == NoteParts.BODY);
        var ended = body.Reason == HoldReasons.HOST_END;
        var sustain = kind == KeyNoteKind.SustainHold;
        var charge = sustain || kind == KeyNoteKind.ReleaseHold;
        var headPoor = head.Result == BmsResults.POOR;
        var tailPoor = tail.Result == BmsResults.POOR;
        var headReached = context.Time >= context.StartTime;
        var beforeTail = context.Time < context.EndTime;
        var started = !ended && (sustain
            ? head.Resolved && !body.Resolved
            : head.Resolved && !headPoor && (!tail.Resolved || (tailPoor && context.Time <= context.EndTime + 50)));
        var holdDeadline = charge && (sustain || !tail.Resolved)
            ? context.EndTime + Time.ToMilliseconds(context.TailDeadline) + 100
            : context.EndTime;
        var keepBody = sustain
            ? started && headPoor && context.Time < holdDeadline
            : !ended && beforeTail && (tail.Reason == HoldReasons.RELEASE || tail.Reason == HoldReasons.DROP);
        // A short unplayed hold can reach the end of its visible body before the head miss is due.
        var reachedTailWithoutStarting = pinUntilTail && !beforeTail && !started;
        var retired = reachedTailWithoutStarting || (tail.Resolved && !started && (sustain || (!headPoor && !keepBody)));
        var keepSuccessfulTailHeld = tail.Resolved && tail.Result is { } grade && recovery_results.Contains(grade);
        var held = started && (sustain ? context.Held || keepSuccessfulTailHeld : !tail.Resolved && context.Held);
        var feedback = (sustain ? sustain_feedback : hold_feedback).Resolve(held, body.Reason == HoldReasons.DROP);

        // beatoraja anchors the visible remainder at the line independently of the hold feedback.
        if (pinUntilTail && headReached && beforeTail && !retired)
            feedback |= HoldFeedback.PinHead;

        var showReleasedStyle = !retired && beforeTail && (started || (tail.Resolved && !headPoor));
        return new HoldPresentation(head.Resolved, keepBody, retired, !sustain && !tailPoor, holdDeadline)
        {
            PrepareHeadPin = head.Resolved && !tail.Resolved,
            HeadReached = headReached,
            KeepVisibleAfterHit = !retired && (beforeTail || (charge && !tail.Resolved)),
        }.WithHoldFeedback(feedback, showReleasedStyle, (!tail.Resolved || (sustain && context.Held))
                                                        && headReached && context.Time <= context.EndTime);
    }
}
