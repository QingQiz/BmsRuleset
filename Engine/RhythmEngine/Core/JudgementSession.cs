using System.Collections.Immutable;
using System.Runtime.InteropServices;

namespace RhythmEngine.Core;

/// <summary>
/// A single-threaded deterministic session. AdvanceTo closes its timestamp: inputs at that timestamp
/// must be submitted together, in source order. Timers can explicitly run before or after those inputs.
/// No wall clock, audio, rendering, framework or source chart types enter this runtime.
/// </summary>
public sealed class JudgementSession
{
    /// <summary>Immutable delta shared by advances with no input or due timer.</summary>
    private static readonly JudgementBatch empty_batch = new([], []);

    /// <summary>Immutable compiled notes, lane indices and scoring opportunities shared by session clones.</summary>
    private readonly Chart chart;

    /// <summary>Profile policies used for score, health, input arbitration and completion.</summary>
    private readonly SessionConfiguration configuration;

    /// <summary>Current immutable rule state for each index in <see cref="Chart.Notes"/>.</summary>
    private readonly NoteState[] states;

    /// <summary>Current timer revision for each note. Queue entries from earlier revisions are stale.</summary>
    private readonly int[] revisions;

    /// <summary>Scanned completed prefix in each lane's source order and its latest end time in microseconds. An empty prefix has an end time of <c>long.MinValue</c>.</summary>
    private readonly (int FirstIncomplete, long LatestEndTime)[] completedLanePrefixes;

    /// <summary>Remembered keysound source per lane. An empty slot has no source and a null array means keysound policy is disabled.</summary>
    private readonly int?[]? keySoundMemory;

    /// <summary>Physical control IDs that are currently down, grouped by lane.</summary>
    private readonly HashSet<int>[] heldControls;

    /// <summary>Pending timer entries ordered by due time, timer phase and chart index. Each entry retains the revision it was scheduled for.</summary>
    private readonly PriorityQueue<(int Index, int Revision), (long Time, TimerOrder Order, int Index)> timers = new();

    /// <summary>Reusable buffer of note indices whose frame callbacks are due.</summary>
    private List<int>? dueFrameTimers;

    /// <summary>Cached adapter from note indices to the profile's frame traversal order.</summary>
    private Comparison<int>? frameTimerComparison;

    /// <summary>Number of chart notes whose rule state has yet to complete.</summary>
    private int remainingNotes;

    /// <summary>Last processed song-clock timestamp in microseconds, or null before advancing the attempt.</summary>
    public long? CurrentTime { get; private set; }

    /// <summary>Latest score accumulators for the attempt.</summary>
    public ScoreState Score { get; private set; }

    /// <summary>Latest health and gauge-layer states for the attempt.</summary>
    public HealthState Health { get; private set; }

    /// <summary>Maximum attainable score for this chart and scoring profile.</summary>
    public double MaximumScore { get; }

    /// <summary>Whether the profile's completion condition is met at the current time.</summary>
    public bool Completed => completedAt(CurrentTime);

    /// <summary>Current progress, clear or failure as evaluated by the health policy.</summary>
    public SessionOutcome Outcome => OutcomeAt(CurrentTime, out _);

    private bool completedAt(long? time)
        => (configuration.EarliestCompletionTime is not { } end || time >= end)
           && (configuration.IsComplete?.Invoke(Score, chart.ScorePlan) ?? remainingNotes == 0);

    /// <summary>Next song-clock target in microseconds for passive settlement, or null when no further advance is needed or scheduled.</summary>
    internal long? NextCompletionStep
    {
        get
        {
            // A single advance to the gate already dispatches all intervening timers in order.
            if (configuration.EarliestCompletionTime is { } end && (CurrentTime == null || CurrentTime < end))
                return end;

            return !Completed && timers.TryPeek(out _, out var next) ? next.Time : null;
        }
    }

    internal SessionOutcome OutcomeAt(long? time, out bool completed)
    {
        completed = completedAt(time);
        return configuration.Health.EvaluateOutcome(new SessionOutcomeContext(completed, Health, Score, chart.ScorePlan));
    }

    /// <summary>Whether the current outcome is a clear.</summary>
    public bool Cleared => Outcome == SessionOutcome.Cleared;

    /// <summary>Number of judgement events emitted in the current attempt, including auxiliary results.</summary>
    public int EventCount { get; private set; }

    /// <summary>Number of note transitions emitted in the current attempt, including silent updates.</summary>
    public int TransitionCount { get; private set; }

    public JudgementSession(Chart chart, SessionConfiguration configuration)
    {
        if (string.IsNullOrWhiteSpace(configuration.ProfileId))
            throw new ArgumentException("A named profile is required.", nameof(configuration));

        this.chart = chart;
        this.configuration = configuration;
        keySoundMemory = configuration.KeySounds == null ? null : new int?[chart.LaneCount];
        states = new NoteState[chart.Notes.Length];
        revisions = new int[states.Length];
        completedLanePrefixes = new (int, long)[chart.LaneCount];
        heldControls = Enumerable.Range(0, chart.LaneCount).Select(_ => new HashSet<int>()).ToArray();
        Score = configuration.Score.InitialState;
        MaximumScore = configuration.Score.MaximumScore(chart.ScorePlan);
        if (!double.IsFinite(MaximumScore) || MaximumScore < 0)
            throw new ArgumentException("The score configuration must declare finite nonnegative score potential.", nameof(configuration));

        Reset();
    }

    private JudgementSession(JudgementSession source)
    {
        chart = source.chart;
        configuration = source.configuration;
        states = (NoteState[])source.states.Clone();
        revisions = new int[states.Length];
        completedLanePrefixes = ((int, long)[])source.completedLanePrefixes.Clone();
        keySoundMemory = source.keySoundMemory?.ToArray();
        heldControls = source.heldControls.Select(c => new HashSet<int>(c)).ToArray();
        TransitionCount = source.TransitionCount;
        EventCount = source.EventCount;
        remainingNotes = source.remainingNotes;
        CurrentTime = source.CurrentTime;
        Score = source.Score;
        Health = source.Health;
        MaximumScore = source.MaximumScore;

        for (var i = 0; i < states.Length; i++)
            schedule(i);
    }

    public JudgementSession Clone() => new(this);

    public NoteSnapshot GetNote(int noteId) => snapshot(chart.NoteIndices[noteId]);

    public ImmutableArray<NoteSnapshot> GetNotes() => [.. Enumerable.Range(0, states.Length).Select(snapshot)];

    public void Reset()
    {
        timers.Clear();
        TransitionCount = 0;
        EventCount = 0;
        Array.Clear(revisions);
        Array.Fill(completedLanePrefixes, (0, long.MinValue));
        if (keySoundMemory != null)
            Array.Clear(keySoundMemory);
        foreach (var controls in heldControls)
            controls.Clear();

        CurrentTime = null;
        Score = configuration.Score.InitialState;
        Health = configuration.Health.InitialState;
        remainingNotes = 0;

        for (var i = 0; i < states.Length; i++)
        {
            states[i] = chart.Notes[i].Rule.CreateState(chart.Notes[i]);
            if (!states[i].Completed)
                remainingNotes++;
            schedule(i);
        }
    }

    /// <summary>
    /// Inputs must be sorted by timestamp, preserving source order for ties, and be later than the
    /// previous closed timestamp. Validate the entire batch before changing the session.
    /// </summary>
    public JudgementBatch AdvanceTo(long time, ReadOnlySpan<InputEvent> inputs = default)
    {
        validateAdvance(time, inputs, allowCurrentTime: false);
        return advance(time, inputs);
    }

    internal JudgementBatch AdvanceFrame(long time, ReadOnlySpan<InputEvent> inputs)
    {
        validateAdvance(time, inputs, allowCurrentTime: true);

        var split = 0;
        while (split < inputs.Length && inputs[split].Time == CurrentTime)
            split++;

        return advance(time, inputs, split);
    }

    private void validateAdvance(long time, ReadOnlySpan<InputEvent> inputs, bool allowCurrentTime)
    {
        if (CurrentTime is { } current && time < current)
            throw new ArgumentOutOfRangeException(nameof(time), "Rewind using Reset and replay, or restore an independent clone.");

        long? previous = null;

        foreach (var input in inputs)
        {
            if (input.Lane < 0 || input.Lane >= chart.LaneCount || input.Time > time
                || (CurrentTime is { } closed && (input.Time < closed || (!allowCurrentTime && input.Time == closed)))
                || (previous is { } p && input.Time < p))
                throw new ArgumentException("Inputs require valid lanes, ascending timestamps in the open advance interval.", nameof(inputs));

            previous = input.Time;
        }
    }

    private JudgementBatch advance(long time, ReadOnlySpan<InputEvent> inputs, int closedInputCount = 0)
    {
        if (inputs.IsEmpty && (!timers.TryPeek(out _, out var next) || next.Time > time))
        {
            // Completion can depend on song time even when no note changes.
            CurrentTime = time;
            return empty_batch;
        }

        var transitions = new List<NoteTransition>();
        var dispatched = ImmutableArray.CreateBuilder<InputDispatch>(inputs.Length);

        // A later batch at the closed timestamp must retain the timer and input order already published.
        appendInputs(inputs[..closedInputCount], transitions, dispatched);
        List<(InputEvent Event, LaneInput State)>? changedInputs = null;
        var index = closedInputCount;

        while (index < inputs.Length)
        {
            var inputTime = inputs[index].Time;
            if (configuration.FrameTimerOrder == null)
                runTimers(inputTime, TimerOrder.BeforeInput, transitions);
            do
            {
                var input = inputs[index++];
                if (updateInputState(input) is { } state)
                    (changedInputs ??= []).Add((input, state));
            } while (index < inputs.Length && inputs[index].Time == inputTime);

            // Sampled hazards observe the physical state for this instant before note judgements mutate scores or health.
            if (configuration.FrameTimerOrder == null)
                runTimers(inputTime, TimerOrder.AfterInputState, transitions);
            if (changedInputs != null)
            {
                foreach (var input in changedInputs)
                    dispatched.Add(applyInput(input.Event, input.State, transitions));

                changedInputs.Clear();
            }

            finishFrame(inputTime, transitions);
        }

        finishFrame(time, transitions);
        CurrentTime = time;
        return new JudgementBatch([.. transitions], dispatched.DrainToImmutable());
    }

    private LaneInput? updateInputState(InputEvent input)
    {
        var controls = heldControls[input.Lane];
        var previouslyHeld = controls.Count > 0;
        var changed = input.Pressed ? controls.Add(input.Control) : controls.Remove(input.Control);
        if (!changed)
            return null;

        return new LaneInput(controls.Count > 0, previouslyHeld);
    }

    public JudgementBatch EndAt(long time)
    {
        validateAdvance(time, [], allowCurrentTime: false);
        var transitions = new List<NoteTransition>();
        finishFrame(time, transitions);
        CurrentTime = time;

        for (var i = 0; i < states.Length; i++)
        {
            if (states[i].Completed) continue;

            var context = contextAt(i, time);
            var update = context.Note.Rule.ApplyEnd(context);
            if (update.State != states[i] || !update.Emissions.IsEmpty)
                applyUpdate(i, context, null, update, transitions);
        }

        return new JudgementBatch([.. transitions], []);
    }

    /// <summary>
    /// Appends a later host batch at the current timestamp. Already dispatched timers keep their order;
    /// replay must retain this batch boundary when callbacks produce more input at the same instant.
    /// </summary>
    public JudgementBatch AppendInputs(ReadOnlySpan<InputEvent> inputs)
    {
        foreach (var input in inputs)
        {
            if (input.Time != CurrentTime || input.Lane < 0 || input.Lane >= chart.LaneCount)
                throw new ArgumentException("Appended inputs must belong to the current timestamp and a valid lane.", nameof(inputs));
        }

        var transitions = new List<NoteTransition>();
        var dispatched = ImmutableArray.CreateBuilder<InputDispatch>(inputs.Length);
        appendInputs(inputs, transitions, dispatched);
        return new JudgementBatch([.. transitions], dispatched.DrainToImmutable());
    }

    private void appendInputs(ReadOnlySpan<InputEvent> inputs, List<NoteTransition> transitions, ImmutableArray<InputDispatch>.Builder dispatched)
    {
        foreach (var input in inputs)
        {
            if (updateInputState(input) is { } state)
                dispatched.Add(applyInput(input, state, transitions));
        }
    }

    private InputDispatch applyInput(InputEvent input, LaneInput laneInput, List<NoteTransition> transitions)
    {
        var firstTransition = transitions.Count;
        ImmutableArray<InputCandidate>.Builder? candidates = null;

        var laneIndex = chart.Lanes[input.Lane];
        var lane = laneIndex.Source;
        ref var prefix = ref completedLanePrefixes[input.Lane];
        while (prefix.FirstIncomplete < lane.Length && states[lane[prefix.FirstIncomplete]].Completed)
        {
            prefix.LatestEndTime = Math.Max(prefix.LatestEndTime, chart.Notes[lane[prefix.FirstIncomplete]].EndTime);
            prefix.FirstIncomplete++;
        }

        var firstIncomplete = prefix.FirstIncomplete;

        var earliestOffset = laneIndex.EarliestOffset;
        var latestStart = earliestOffset == long.MinValue || input.Time >= long.MaxValue + earliestOffset
            ? long.MaxValue
            : input.Time - earliestOffset;
        for (var i = firstIncomplete; i < lane.Length; i++)
        {
            var index = lane[i];
            var note = chart.Notes[index];
            if (note.StartTime > latestStart)
            {
                if (laneIndex.IsTimeOrdered)
                    break;

                continue;
            }

            var state = states[index];
            if (state.Completed)
                continue;

            // A single target can be handed to arbitration without copying a partially filled buffer.
            if (note.Rule.GetCandidate(new NoteContext(note, state, input.Time, laneInput), input, index) is { } candidate)
                (candidates ??= ImmutableArray.CreateBuilder<InputCandidate>(1)).Add(candidate);
        }

        foreach (var candidate in configuration.SelectCandidates(new InputArbitrationContext(input, candidates?.DrainToImmutable() ?? [], laneInput)))
            applyCandidate(candidate.NoteIndex, input, laneInput, transitions);
        var count = transitions.Count - firstTransition;
        if (!input.Pressed || configuration.KeySounds is not { } keySounds)
            return new InputDispatch(input, firstTransition, count);

        var soundContext = new KeySoundContext(input, chart, CollectionsMarshal.AsSpan(transitions).Slice(firstTransition, count),
            this, laneIndex.IsTimeOrdered ? firstIncomplete : 0);
        var decision = keySounds.Select(soundContext, keySoundMemory![input.Lane]);
        keySoundMemory[input.Lane] = decision.Remember;
        return new InputDispatch(input, firstTransition, count, decision.Playback);
    }

    private void applyCandidate(int index, InputEvent input, LaneInput laneInput, List<NoteTransition> transitions)
    {
        var note = chart.Notes[index];
        var context = new NoteContext(note, states[index], input.Time, laneInput);
        var update = note.Rule.ApplyInput(context, input);
        applyUpdate(index, context, input, update, transitions);

        if (update.Emissions.IsEmpty || configuration.Retirement is not { } retirement
                                     || retirement.BoundaryAfterHit(update) is not { } boundary)
            return;

        var lane = chart.Lanes[note.Lane];
        var start = 0;
        if (lane.IsTimeOrdered)
        {
            var prefix = completedLanePrefixes[note.Lane];
            // A completed overlapping hold can still stop retirement of the objects behind it.
            if (prefix.LatestEndTime >= boundary)
                return;

            start = prefix.FirstIncomplete;
        }

        for (var i = start; i < lane.ByTime.Length; i++)
        {
            var earlierIndex = lane.ByTime[i];
            var earlier = chart.Notes[earlierIndex];
            if (earlier.EndTime >= boundary)
                break;

            if (states[earlierIndex].Completed)
                continue;

            var earlierContext = new NoteContext(earlier, states[earlierIndex], input.Time, laneInput);
            applyUpdate(earlierIndex, earlierContext, null, retirement.Retire(earlierContext), transitions);
        }
    }

    private void finishFrame(long time, List<NoteTransition> transitions)
    {
        if (configuration.FrameTimerOrder == null)
        {
            runTimers(time, TimerOrder.AfterInput, transitions);
            return;
        }

        if (!timers.TryPeek(out _, out var next) || next.Time > time)
            return;

        // Drawables with overdue timers each receive one update, in playfield traversal order.
        var due = dueFrameTimers ??= [];
        due.Clear();
        while (timers.TryPeek(out var pending, out var priority) && priority.Time <= time)
        {
            timers.Dequeue();
            if (pending.Revision == revisions[pending.Index])
                due.Add(pending.Index);
        }

        if (due.Count > 1)
            due.Sort(frameTimerComparison ??= (first, second) => configuration.FrameTimerOrder!(chart.Notes[first], chart.Notes[second]));

        foreach (var index in due)
            applyTimer(index, time, transitions);
    }

    private void runTimers(long time, TimerOrder throughOrder, List<NoteTransition> transitions)
    {
        while (timers.TryPeek(out var pending, out var priority)
               && (priority.Time < time || (priority.Time == time && priority.Order <= throughOrder)))
        {
            timers.Dequeue();
            if (pending.Revision != revisions[pending.Index])
                continue;

            applyTimer(pending.Index, priority.Time, transitions);
        }
    }

    private void applyTimer(int index, long time, List<NoteTransition> transitions)
    {
        var context = contextAt(index, time);
        applyUpdate(index, context, null, context.Note.Rule.ApplyTimer(context), transitions);
    }

    private void applyUpdate(int index, NoteContext context, InputEvent? input, NoteUpdate update, List<NoteTransition> transitions)
    {
        var time = context.Time;
        if ((update.State.Completed && update.State.NextTimer != null)
            || (update.State.NextTimer is { } next && next.Time <= time))
            throw new InvalidOperationException("A rule must complete without a timer or schedule strictly after its current invocation.");

        var before = snapshot(context with
        {
            Input = context.Input with
            {
                Held = context.Input.PreviouslyHeld,
            },
        });
        if (!before.Completed && update.State.Completed)
            remainingNotes--;
        states[index] = update.State;

        if (context.State.NextTimer != update.State.NextTimer)
        {
            revisions[index]++;
            schedule(index);
        }

        var note = chart.Notes[index];
        var judgements = ImmutableArray.CreateBuilder<JudgementResult>(update.Emissions.Length);

        foreach (var emission in update.Emissions)
        {
            var judgement = new JudgementEvent(EventCount, note.Id, note.Lane, emission.Part, emission.Result,
                time, emission.ExpectedTime, emission.Offset) { SuppressPenalty = emission.SuppressPenalty };
            judgement = configuration.Score.TransformResult?.Invoke(Score, judgement) ?? judgement;
            chart.ScorePlan.OpportunitiesByPart.TryGetValue((note.Id, emission.Part), out var opportunity);
            Score = configuration.Score.Reduce(Score, new ScoreContext(judgement, opportunity, chart.ScorePlan));
            Health = configuration.Health.Reduce(new HealthContext(judgement, Health, Score, chart.ScorePlan));
            judgements.Add(new JudgementResult(judgement, Score, Health));
            EventCount++;
        }

        var transition = new NoteTransition(TransitionCount++, time, input, before, snapshot(context with { State = update.State }),
            judgements.MoveToImmutable(), OutcomeAt(time, out _));
        if (configuration.KeySounds?.TransitionSounds?.Invoke(transition) is { IsDefaultOrEmpty: false } sounds)
            transition = transition with { KeySounds = sounds };
        transitions.Add(transition);
        if (configuration.KeySounds?.Observe is { } observe)
            keySoundMemory![note.Lane] = observe(transition, keySoundMemory[note.Lane]);
    }

    private NoteSnapshot snapshot(int index) => SnapshotAt(index, CurrentTime ?? 0);

    internal bool IsNoteCompleted(int index) => states[index].Completed;

    internal ImmutableArray<NotePartState> GetPartsAt(int index, long time)
    {
        var context = contextAt(index, time);
        return context.Note.Rule.GetParts(context);
    }

    internal NoteSnapshot SnapshotAt(int index, long time) => snapshot(contextAt(index, time));

    private NoteContext contextAt(int index, long time)
    {
        var note = chart.Notes[index];
        var held = heldControls[note.Lane].Count > 0;
        return new NoteContext(note, states[index], time, new LaneInput(held, held));
    }

    private static NoteSnapshot snapshot(NoteContext context)
        => new(context.Note.Id, context.Note.Lane, context.State.Completed, context.Note.Rule.GetParts(context), context.Input.Held);

    private void schedule(int index)
    {
        if (states[index].NextTimer is { } timer)
            timers.Enqueue((index, revisions[index]), (timer.Time, timer.Order, index));
    }
}
