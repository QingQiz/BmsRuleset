using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using RhythmEngine.Core;
using RhythmEngine.Hosting;
using RhythmEngine.Profiles.Common;
using osu.Game.Rulesets.BmsRuleset.Beatmaps.Objects;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Configuration;
using osu.Game.Rulesets.BmsRuleset.IO.Input;

namespace osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement;

/// <summary>Maps host input and engine output; it contains no timing or note-lifecycle decisions.</summary>
internal sealed class BmsJudgementEngine
{
    private readonly Func<int, IBmsJudgementOutput> outputFor;
    private readonly List<InputEvent> pendingInputs = [];
    private readonly int[] pressed;
    // The session is already at the end of the batch while callbacks observe one transition at a time.
    private readonly NoteSnapshot?[] snapshots;
    private readonly Dictionary<int, BmsLandmineState> mines = [];

    /// <summary>Simulation time (ms) and rate at deferred presses. Grades and offsets belong to the engine snapshot.</summary>
    private readonly Dictionary<int, (double Time, double Rate)> deferredClocks = [];
    /// <summary>Frozen rules, note mapping and layout used by this attempt and its replay rebuilds.</summary>
    internal BmsEngineChart Compiled { get; }
    private readonly Func<BmsEngineChart, HealthConfiguration>? healthFactory;
    private IGameplaySession? session;
    private readonly Action<SessionFrame>? stateChanged;
    private bool processing;

    internal BmsJudgementEngine(BmsEngineChart compiled, Func<int, IBmsJudgementOutput> outputFor,
                                Func<BmsEngineChart, HealthConfiguration>? healthFactory = null, Action<SessionFrame>? stateChanged = null)
    {
        Compiled = compiled;
        this.outputFor = outputFor;
        this.healthFactory = healthFactory;
        this.stateChanged = stateChanged;
        pressed = new int[compiled.Chart.LaneCount];
        snapshots = new NoteSnapshot?[compiled.Chart.Notes.Length];
    }

    internal bool HasPendingInputs => pendingInputs.Count > 0;

    internal double CurrentTime => session?.Time / 1000.0 ?? double.NaN;

    internal bool IsBeforeCurrentTime(double time) => Time.FromMilliseconds(time) < session?.Time;

    internal NoteSnapshot GetNote(BmsHitObject note)
    {
        var id = Compiled.Ids[note];
        return snapshots[id] ??= Compiled.Chart.Notes[id].InitialSnapshot();
    }

    internal int GetPressedDirections(int column) => pressed[column];

    internal BmsLandmineState GetLandmineState(BmsLandmine note) => mines.GetValueOrDefault(Compiled.Ids[note]);

    internal void Reset()
    {
        session = null;
        pendingInputs.Clear();
        Array.Clear(pressed);
        Array.Clear(snapshots);
        mines.Clear();
        deferredClocks.Clear();
    }

    internal void QueueInput(InputEvent input) => pendingInputs.Add(input);

    internal bool QueueAction(long time, BmsAction action, bool down)
    {
        if (BmsKeyBindingConfiguration.ActionToColumn(action, Compiled.Layout) is not { } column)
            return false;

        QueueInput(new InputEvent(time, column, down, BmsKeyBindingConfiguration.IsReverseScratch(action) ? 1 : 0));
        return true;
    }

    internal void ProcessFrame(in BmsFrameContext frame, double elapsed, BmsJudgementAlgorithm? algorithm = BmsJudgementAlgorithm.Combo,
                               bool keepCurrentTickOpen = false)
    {
        if (processing) throw new InvalidOperationException("Result observers cannot recursively process a frame.");

        // A live seek rebuilds at the master clock's target before the frame-stable clock catches up.
        var tick = Time.FromMilliseconds(frame.SimulationTime);
        if (frame.IsRewinding || elapsed < 0 || tick < session?.Time)
        {
            pendingInputs.Clear();
            return;
        }

        var count = pendingInputs.Count;
        if (keepCurrentTickOpen)
        {
            // Parent input can still arrive at the frame-stable clock's current tick before its next update.
            // Close only complete ticks so hazards sample the final held state exactly once.
            while (count > 0 && pendingInputs[count - 1].Time == tick)
                count--;
            tick--;
            if (tick <= session?.Time)
                return;
        }

        session ??= createSession(algorithm);
        processing = true;

        try
        {
            // The engine consumes the span synchronously. Host callbacks run when the resulting frame is published.
            var advanced = session.AdvanceFrame(tick, CollectionsMarshal.AsSpan(pendingInputs)[..count]);
            publishFrame(advanced, frame, null);
        }
        finally
        {
            pendingInputs.RemoveRange(0, count);
            processing = false;
        }
    }

    internal void CompleteLongNotesAtEnd(in BmsFrameContext frame)
    {
        session ??= createSession(null);
        var ended = session.EndAt(Time.FromMilliseconds(frame.SimulationTime));
        publishFrame(ended, frame, null);
    }

    internal void AdvanceReplay(ReplaySimulation replay, double? targetTime, BmsJudgementAlgorithm algorithm,
                                Func<double, BmsFrameContext> frameAt, CancellationToken cancellationToken)
    {
        if (processing) throw new InvalidOperationException("Result observers cannot recursively process a frame.");

        cancellationToken.ThrowIfCancellationRequested();
        session ??= createSession(algorithm);
        processing = true;
        try
        {
            replay.AdvanceTo(session, targetTime, (time, frame) => publishFrame(frame, frameAt(time), frameAt), cancellationToken);
        }
        finally
        {
            processing = false;
        }
    }

    private void publishFrame(SessionFrame batch, BmsFrameContext frame, Func<double, BmsFrameContext>? replayContextAt)
    {
        var transitions = batch.Transitions.AsSpan();
        var cursor = 0;

        foreach (var dispatch in batch.Inputs)
        {
            var first = dispatch.FirstTransitionIndex;
            publish(transitions.Slice(cursor, first - cursor), frame, replayContextAt);
            var input = dispatch.Input;
            if (input.Pressed) pressed[input.Lane] |= 1 << input.Control;
            else pressed[input.Lane] &= ~(1 << input.Control);
            publish(transitions.Slice(first, dispatch.TransitionCount), frame, replayContextAt);

            // Reconstruction restores gameplay state, not the audio of every input traversed on the way.
            if (replayContextAt == null && dispatch.KeySound is { } sound)
                outputFor(input.Lane).PlayKeySound(Compiled.KeySoundSource(sound.SourceId), sound);

            cursor = first + dispatch.TransitionCount;
        }

        publish(transitions[cursor..], frame, replayContextAt);
        stateChanged?.Invoke(batch);
    }

    private IGameplaySession createSession(BmsJudgementAlgorithm? algorithm)
    {
        var health = healthFactory?.Invoke(Compiled) ?? Compiled.Configuration.Health;
        return new GameplaySession(Compiled.Chart, Compiled.Profile.ConfigureSession(Compiled, algorithm, health));
    }

    private BmsLongNoteEndpointResult endpoint(BmsLongNote note, NotePartState part, (double Time, double Rate) clock)
    {
        var kind = part.Part == NoteParts.HEAD ? BmsLongNoteEndpointKind.Head : BmsLongNoteEndpointKind.Tail;
        return new BmsLongNoteEndpointResult(note, kind, clock.Time, clock.Rate, Compiled.Profile.HitResultFor(part.Result))
        {
            EngineOffset = part.Offset,
        };
    }

    private void publish(ReadOnlySpan<NoteTransition> transitions, BmsFrameContext frame, Func<double, BmsFrameContext>? replayContextAt)
    {
        foreach (var transition in transitions)
        {
            var note = Compiled.Objects[transition.After.Id];
            var output = outputFor(note.Column);
            // Microsecond rounding must not make the framework revert a result as being ahead of its clock.
            var eventTime = Math.Min(transition.Time / 1000.0, frame.SimulationTime);
            var step = replayContextAt?.Invoke(eventTime) ?? frame with { SimulationTime = eventTime };
            snapshots[transition.After.Id] = transition.After;

            foreach (var judgement in transition.Judgements)
            {
                step = step with { EngineResult = judgement };
                var result = judgement.Event;
                var type = Compiled.Profile.HitResultFor(result.Result);

                var eventKind = Compiled.Rules.EventKind(result);
                if (eventKind is GameplayEventKind.EmptyInput or GameplayEventKind.NonConsumingHit)
                    output.ApplyNonConsumingResult(note, type, step);
                else if (note is BmsLandmine mine)
                {
                    mines[result.NoteId] = new BmsLandmineState(step.SimulationTime, eventKind == GameplayEventKind.MineHit);

                    if (eventKind == GameplayEventKind.MineHit)
                    {
                        if (replayContextAt == null) output.PlayLandmineSample(mine);
                        output.ApplyMainResult(mine, type, step, false);
                    }

                    output.PublishState(mine, mines[result.NoteId], step);
                }
                else if (eventKind == GameplayEventKind.Auxiliary)
                    output.ApplyBodyTick(step);
                else if (note is BmsLongNote hold)
                {
                    var settlement = Compiled.Rules.SettleHold(transition.After, result);
                    if (settlement.Kind == HoldSettlementKind.Deferred)
                    {
                        deferredClocks[result.NoteId] = (step.SimulationTime, step.GameplayRate);
                        continue;
                    }

                    var clock = deferredClocks.Remove(result.NoteId, out var deferred) ? deferred : (step.SimulationTime, step.GameplayRate);
                    var first = endpoint(hold, settlement.First, clock);
                    if (settlement.Kind == HoldSettlementKind.Additional)
                        output.ApplySyntheticEndpoint(first, step, result.SuppressPenalty);
                    else
                    {
                        BmsLongNoteEndpointResult[] endpoints = settlement.Second is { } second
                            ? [first, endpoint(hold, second, (step.SimulationTime, step.GameplayRate))]
                            : [first];
                        output.ApplyMainResult(hold, type, endpoints, step, result.SuppressPenalty);
                    }
                }
                else
                    output.ApplyMainResult(note, type, step, result.SuppressPenalty);
            }

            if (replayContextAt == null)
            {
                foreach (var sound in transition.KeySounds)
                    output.PlayKeySound(Compiled.KeySoundSource(sound.SourceId), sound);
            }

            if (note is BmsLongNote longNote) output.PublishState(longNote, transition.After, step);
        }
    }
}
