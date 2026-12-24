using System.Collections.Immutable;

namespace RhythmEngine.Core;

/// <summary>A sample source ID and, optionally, one of its parts. The host owns the samples.</summary>
/// <param name="SourceId">Host-assigned ID of the sample source selected by the ruleset.</param>
/// <param name="Part">Specific endpoint or component of the source, or null to use its default sample.</param>
/// <param name="Action">Playback operation to apply to the selected sample.</param>
public readonly record struct KeySound(int SourceId, PartId? Part = null, KeySoundAction Action = KeySoundAction.Play);

/// <summary>Command the host applies to a keysound source.</summary>
public enum KeySoundAction
{
    /// <summary>Start playback of the selected sample.</summary>
    Play,

    /// <summary>Stop playback of the selected sample.</summary>
    Stop,

    /// <summary>Silence the sample while its playback position continues.</summary>
    Mute,

    /// <summary>Restore the sample's audible level.</summary>
    Unmute,
}

/// <summary>Playback for this press and the source to retain for future presses.</summary>
/// <param name="Playback">Command for the current input. Null produces no playback command.</param>
/// <param name="Remember">Source ID to store in the lane after selection, or null to clear the lane's memory.</param>
public readonly record struct KeySoundDecision(KeySound? Playback, int? Remember);

public readonly ref struct KeySoundContext
{
    /// <summary>Live judgement session providing read-only note queries during this selection.</summary>
    private readonly JudgementSession session;

    /// <summary>Press whose playback is being selected.</summary>
    public InputEvent Input { get; }

    /// <summary>Compiled chart providing source note IDs and lane ordering.</summary>
    public Chart Chart { get; }

    /// <summary>Note transitions produced by this press, in application order.</summary>
    public ReadOnlySpan<NoteTransition> Transitions { get; }

    /// <summary>First lane-list position after the known completed prefix. Zero allows a full scan.</summary>
    internal int FirstIncomplete { get; }

    internal KeySoundContext(InputEvent input, Chart chart, ReadOnlySpan<NoteTransition> transitions, JudgementSession session, int firstIncomplete)
    {
        Input = input;
        Chart = chart;
        Transitions = transitions;
        this.session = session;
        FirstIncomplete = firstIncomplete;
    }

    public NoteSnapshot GetNote(int id) => session.SnapshotAt(Chart.NoteIndices[id], Input.Time);

    internal bool IsCompleted(int index) => session.IsNoteCompleted(index);

    internal ImmutableArray<NotePartState> GetParts(int index) => session.GetPartsAt(index, Input.Time);
}

/// <param name="context">Press and its ordered note transitions.</param>
/// <param name="remembered">Previous source ID for this lane, or null if memory is empty.</param>
/// <returns>Playback command and the next remembered source for this lane.</returns>
public delegate KeySoundDecision SelectKeySound(KeySoundContext context, int? remembered);

/// <summary>Null delegates to the next rule. A decision with no playback stops selection silently.</summary>
/// <param name="context">Press and its ordered note transitions.</param>
/// <param name="remembered">Previous source ID for this lane, or null if memory is empty.</param>
public delegate KeySoundDecision? KeySoundRule(KeySoundContext context, int? remembered);

/// <summary>Selects press feedback in input order. Transition observers can update the same lane memory even without a press.</summary>
/// <param name="Select">Chooses playback and the next remembered source for a press.</param>
/// <param name="Observe">Optional reducer of the remembered source after a note transition. Null leaves memory updates to press selection.</param>
public sealed record KeySoundPolicy(SelectKeySound Select, Func<NoteTransition, int?, int?>? Observe = null)
{
    /// <summary>Optional source of playback commands emitted directly by a note transition.</summary>
    public Func<NoteTransition, ImmutableArray<KeySound>>? TransitionSounds { get; init; }

    public KeySoundPolicy WithTransitionSounds(params Func<NoteTransition, KeySound?>[] rules)
    {
        var sequence = rules.ToArray();
        return this with
        {
            TransitionSounds = transition =>
            {
                KeySound? first = null;
                ImmutableArray<KeySound>.Builder? sounds = null;
                foreach (var rule in sequence)
                {
                    if (rule(transition) is not { } sound)
                        continue;

                    if (first == null)
                    {
                        first = sound;
                        continue;
                    }

                    if (sounds == null)
                    {
                        sounds = ImmutableArray.CreateBuilder<KeySound>(sequence.Length);
                        sounds.Add(first.Value);
                    }

                    sounds.Add(sound);
                }

                if (first is not { } firstResult)
                    return [];
                if (sounds == null)
                    return [firstResult];

                return sounds.DrainToImmutable();
            },
        };
    }

    public static KeySoundPolicy FirstOf(params KeySoundRule[] rules)
    {
        var sequence = rules.ToArray();
        return new((context, remembered) =>
        {
            foreach (var rule in sequence)
            {
                if (rule(context, remembered) is { } decision)
                    return decision;
            }

            return new(null, remembered);
        });
    }
}
