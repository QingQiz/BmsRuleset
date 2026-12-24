#nullable enable
using osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement.Profiles;
using System;
using System.Collections.Generic;
using System.Linq;
using RhythmEngine.Core;
using RhythmEngine.Profiles.Common;
using RhythmEngine.Profiles.Patterns;
using osu.Game.Rulesets.BmsRuleset.Beatmaps;
using osu.Game.Rulesets.BmsRuleset.Beatmaps.Objects;
using osu.Game.Rulesets.BmsRuleset.BmsParser;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement;
using osu.Game.Rulesets.Scoring;

namespace osu.Game.Rulesets.BmsRuleset.Tests.Normal.Gameplay.Judgement;

/// <summary>
/// Drives the production column operations without creating a Drawable or a second rule implementation.
/// </summary>
internal sealed class BmsLongNoteTestContext
{
    internal BmsLongNote Note { get; }
    internal BmsJudgementEngine Engine { get; }
    internal BmsRecordingJudgementOutput Output { get; } = new();
    internal BmsLongNoteState State => Engine.GetLongNoteState(Note);
    internal List<(HitResult Result, IReadOnlyList<BmsLongNoteEndpointResult> Endpoints)> MainResults { get; } = [];
    internal List<(BmsLongNoteState State, BmsFrameContext Frame)> Publications { get; } = [];
    internal IEnumerable<HitResult> Results => MainResults.Select(r => r.Result);

    internal IEnumerable<(double endpointTime, double eventTime, HitResult result)> MainEndpoints
        => MainResults.SelectMany(r => r.Endpoints.Select(e => (e.ExpectedTime, e.EventTime, e.Result)));

    internal IEnumerable<(double endpointTime, double eventTime, HitResult result)> SyntheticEndpoints
        => Output.SyntheticEndpoints.Select(e => (e.ExpectedTime, e.EventTime, e.Result));

    internal int HeadPublications { get; private set; }
    internal int FinishedPublications => Publications.Count(p => !p.Frame.IsRewinding && p.State.TailJudged && !p.State.LongNoteStarted);
    private BmsLongNoteState lastState;
    private readonly List<Operation> operations = [];
    private bool replaying;
    private double currentTime = double.NegativeInfinity;
    internal Action? BeforeRebuild;
    internal Action<double>? BeforeOperation;

    internal BmsLongNoteTestContext(BmsLongNoteMode mode, double start = 1000, double duration = 500,
                                    int column = 1, int rank = 2, BmsLayoutVariant layout = BmsLayoutVariant.Bme7K)
        : this(new BmsLongNote
        {
            Kind = mode.ToNoteKind(),
            StartTime = start, Duration = duration, Column = column,
            Beatmap = new BmsBeatmap { LayoutVariant = layout, Rank = rank, LockedLongNoteMode = mode },
        })
    {
    }

    internal BmsLongNoteTestContext(BmsLongNote note,
                                    Func<BmsEngineChart, HealthConfiguration>? healthFactory = null,
                                    BmsHitObject[]? notes = null, GameplayProfile? profile = null)
    {
        Note = note;
        var beatmap = (BmsBeatmap)note.Beatmap;
        beatmap.HitObjects = [.. notes ?? [note]];
        foreach (var source in beatmap.HitObjects)
            source.Beatmap = beatmap;
        Engine = new BmsJudgementEngine(new BmsEngineChart(beatmap, profile), _ => Output, healthFactory);

        Output.ResultApplied = (_, _) => MainResults.Add((Output.GetMainResult(Note).Type, Output.GetEndpoints(Note).ToArray()));
        Output.StatePublished = (_, state, frame) =>
        {
            Publications.Add((state, frame));
            if (!frame.IsRewinding && state.HeadJudged && !lastState.HeadJudged && state.HeadResult != HitResult.Meh)
                HeadPublications++;
            lastState = state;
        };
    }

    internal bool Press(double time, double rate = 1)
    {
        record(time, () => Press(time, rate));
        var previous = State.HeadJudged;
        Engine.QueueInput(time, Note.Column, true, false);
        Engine.ProcessFrame(new BmsFrameContext(time, rate), 0);
        return !previous && State.HeadJudged;
    }

    internal bool Repress(double time)
    {
        record(time, () => Repress(time));
        var publications = Publications.Count;
        var results = Output.MainResults;
        Engine.QueueInput(time, Note.Column, true, false);
        Engine.ProcessFrame(new BmsFrameContext(time, 1), 0);
        return Output.MainResults > results || (Publications.Count > publications && Publications[^1].Frame.SimulationTime == time);
    }

    internal bool Release(double inputTime, double? simulationTime = null)
    {
        record(simulationTime ?? inputTime, () => Release(inputTime, simulationTime));
        var wasJudged = State.TailJudged;
        Engine.QueueInput(inputTime, Note.Column, false, false);
        Engine.ProcessFrame(new BmsFrameContext(simulationTime ?? inputTime, 1), 0);
        var tail = Engine.GetNote(Note).Parts.Single(part => part.Part == NoteParts.TAIL);
        return !wasJudged && (tail.Reason == HoldReasons.RELEASE || tail.Reason == HoldReasons.DROP);
    }

    internal void Frame(double time, double elapsed, bool holding)
    {
        if (!replaying && time < currentTime)
        {
            Rewind(time);
            return;
        }

        record(time, () => Frame(time, elapsed, holding), holding, time - elapsed);
        if ((Engine.GetPressedDirections(Note.Column) != 0) != holding)
            Engine.QueueInput(time - elapsed, Note.Column, holding, false);
        Engine.ProcessFrame(new BmsFrameContext(time, 1), elapsed);
    }

    internal void Passive(double time)
    {
        record(time, () => Passive(time));
        Engine.ProcessFrame(new BmsFrameContext(time, 1), 0);
    }

    internal void End(double time)
    {
        record(time, () => End(time));
        Engine.CompleteLongNotesAtEnd(new BmsFrameContext(time, 1));
    }

    internal void Rewind(double time)
    {
        var previous = operations.ToArray();
        operations.Clear();
        BeforeRebuild?.Invoke();
        Output.Reset();
        MainResults.Clear();
        Publications.Clear();
        HeadPublications = 0;
        lastState = default;
        currentTime = double.NegativeInfinity;
        Engine.Reset();
        replaying = true;

        try
        {
            foreach (var operation in previous)
            {
                if (operation.Time > time)
                {
                    if (operation.StartTime <= time && operation.Holding is { } holding)
                    {
                        var elapsed = time - operation.StartTime.Value;
                        operations.Add(new Operation(time, () => Frame(time, elapsed, holding), holding, operation.StartTime));
                        Frame(time, elapsed, holding);
                    }

                    break;
                }

                operation.Apply();
                operations.Add(operation);
            }
        }
        finally
        {
            replaying = false;
            currentTime = time;
        }
    }

    private void record(double time, Action apply, bool? holding = null, double? startTime = null)
    {
        BeforeOperation?.Invoke(time);
        currentTime = time;
        if (!replaying) operations.Add(new Operation(time, apply, holding, startTime));
    }

    private sealed record Operation(double Time, Action Apply, bool? Holding, double? StartTime);

    internal HoldPresentation Presentation(bool held = false, double time = 0)
        => Engine.Compiled.PresentHold(Note, Engine.GetNote(Note), time, held);
}
