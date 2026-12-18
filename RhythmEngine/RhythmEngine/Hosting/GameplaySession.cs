using System.Collections.Immutable;
using RhythmEngine.Core;

namespace RhythmEngine.Hosting;

/// <summary>
/// Separates incremental presentation from replay reconstruction. A generation change invalidates
/// the game's previous presentation state; reconstruction events must not retrigger live audio.
/// </summary>
public sealed class GameplaySession : IGameplaySession
{
    /// <summary>Compiled chart shared across the live attempt and replay reconstruction.</summary>
    private readonly Chart chart;

    /// <summary>Profile used to create each judgement session.</summary>
    private readonly SessionConfiguration configuration;

    /// <summary>Mutable judgement session for the current attempt or reconstructed position.</summary>
    private JudgementSession session;

    /// <summary>Presentation version incremented after each restart or successful reconstruction.</summary>
    private long generation;

    /// <inheritdoc />
    public string ProfileId => configuration.ProfileId;

    /// <inheritdoc />
    public long? Time => session.CurrentTime;

    /// <inheritdoc />
    public long? NextCompletionStep => session.NextCompletionStep;

    /// <inheritdoc />
    public SessionFrame Current => frame([], [], true);

    public GameplaySession(Chart chart, SessionConfiguration configuration)
    {
        this.chart = chart;
        this.configuration = configuration;
        session = new JudgementSession(chart, configuration);
    }

    private GameplaySession(GameplaySession source)
    {
        chart = source.chart;
        configuration = source.configuration;
        session = source.session.Clone();
        generation = source.generation;
    }

    public SessionFrame AdvanceTo(long time, ReadOnlySpan<InputEvent> inputs = default)
        => frame(session.AdvanceTo(time, inputs));

    public SessionFrame AdvanceFrame(long time, ReadOnlySpan<InputEvent> inputs = default)
        => frame(session.AdvanceFrame(time, inputs));

    public SessionFrame EndAt(long time) => frame(session.EndAt(time));

    public SessionFrame Reconstruct(long time, ReadOnlySpan<InputEvent> replayInputs)
    {
        // Build independently so invalid replay input leaves the live session usable.
        var rebuilt = new JudgementSession(chart, configuration);
        var batch = rebuilt.AdvanceTo(time, replayInputs);
        session = rebuilt;
        generation++;
        return frame(batch.Transitions, [], true);
    }

    public SessionFrame Restart()
    {
        session.Reset();
        generation++;
        return Current;
    }

    public IGameplaySession Clone() => new GameplaySession(this);

    public NoteSnapshot GetNote(int noteId) => session.GetNote(noteId);

    private SessionFrame frame(JudgementBatch batch) => frame(batch.Transitions, batch.Inputs, false);

    private SessionFrame frame(ImmutableArray<NoteTransition> transitions, ImmutableArray<InputDispatch> inputs, bool isSnapshot)
    {
        var outcome = session.OutcomeAt(session.CurrentTime, out var completed);
        return new SessionFrame(generation, isSnapshot, session.CurrentTime, transitions, isSnapshot ? session.GetNotes() : [],
            session.Score, session.Health, session.MaximumScore, completed, outcome)
        {
            Inputs = inputs,
        };
    }
}
