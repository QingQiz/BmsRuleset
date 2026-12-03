#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using osu.Framework.Input.StateChanges;
using osu.Framework.Input.StateChanges.Events;
using osu.Framework.Input.States;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Replays;
using osu.Game.Rulesets.BmsRuleset.IO.Input;
using osu.Game.Rulesets.UI;
using static osu.Game.Input.Handlers.ReplayInputHandler;

namespace osu.Game.Rulesets.BmsRuleset.Tests.Normal.Replay;

[TestFixture]
public class BmsFramedReplayInputHandlerTest
{
    [Test]
    public void ActionTransitionsMatchFrameworkEvents()
    {
        BmsAction[][] states =
        [
            [],
            [BmsAction.Key1],
            [BmsAction.Key2],
            [BmsAction.Key1, BmsAction.Key2],
            [BmsAction.Key2, BmsAction.Key1],
            [BmsAction.Scratch, BmsAction.P2ScratchReverse, BmsAction.P2PmsKey9],
            [BmsAction.Key1, BmsAction.Key1, BmsAction.Key2, BmsAction.Key2],
            [BmsAction.Key2, BmsAction.Key2, BmsAction.Key3, BmsAction.Key3],
            Enum.GetValues<BmsAction>(),
        ];
        var frames = states.SelectMany(previous => states.SelectMany(current => new[] { previous, current }))
                           .Select((actions, i) => new BmsReplayFrame(i * 1000, actions)).ToArray();
        using var handler = new BmsFramedReplayInputHandler(new osu.Game.Replays.Replay { Frames = [.. frames] });
        var state = new RulesetInputManagerInputState<BmsAction>(new InputState());
        var expectedState = new RulesetInputManagerInputState<BmsAction>(new InputState());
        var actual = new InputReceiver();
        var expected = new InputReceiver();
        var inputs = new List<IInput>();
        foreach (var frame in frames)
        {
            Assert.That(handler.SetFrameFromTime(frame.Time), Is.EqualTo(frame.Time));
            inputs.Clear();
            handler.CollectPendingInputs(inputs);
            foreach (var input in inputs) input.Apply(state, actual);
            new ReplayState<BmsAction> { PressedActions = frame.Actions }.Apply(expectedState, expected);

            Assert.That(actual.Changes[^1].Released, Is.EqualTo(expected.Changes[^1].Released));
            Assert.That(actual.Changes[^1].Pressed, Is.EqualTo(expected.Changes[^1].Pressed));
            Assert.That(state.LastReplayState, Is.SameAs(inputs.OfType<ReplayState<BmsAction>>().Single()));
        }
        Assert.That(actual.States, Is.EqualTo(expected.States));
    }

    [Test]
    public void HeldInputSettlesOnceAtTheTerminalFrame()
    {
        var replay = new osu.Game.Replays.Replay
        {
            Frames = [new BmsReplayFrame(1000, BmsAction.Key1), new BmsReplayFrame(1500, BmsAction.Key1)],
        };
        var stops = new List<double>();
        using var handler = new BmsFramedReplayInputHandler(replay, stops.Add);
        var state = new RulesetInputManagerInputState<BmsAction>(new InputState());
        var receiver = new InputReceiver();
        foreach (var time in new[] { 1000, 1500, 1500 })
        {
            handler.SetFrameFromTime(time);
            var inputs = new List<IInput>();
            handler.CollectPendingInputs(inputs);
            foreach (var input in inputs) input.Apply(state, receiver);
        }

        Assert.That(stops, Is.EqualTo(new[] { 1500d }));
        Assert.That(replay.Frames.OfType<BmsReplayFrame>().Last().Actions, Is.EqualTo(new[] { BmsAction.Key1 }));
    }

    [Test]
    public void SameTimestampReleaseAndRepressAreCollectedInOneBatch()
    {
        var replay = new osu.Game.Replays.Replay
        {
            Frames = [new BmsReplayFrame(0), new BmsReplayFrame(1000, BmsAction.Key1), new BmsReplayFrame(1000), new BmsReplayFrame(1000, BmsAction.Key1), new BmsReplayFrame(2000)],
        };
        using var handler = new BmsFramedReplayInputHandler(replay);
        handler.SetFrameFromTime(2000);
        handler.CollectPendingInputs([]);
        Assert.That(handler.SetFrameFromTime(2000), Is.EqualTo(1000));
        var inputs = new List<IInput>();
        handler.CollectPendingInputs(inputs);
        Assert.That(inputs.OfType<ReplayState<BmsAction>>().Select(state => state.PressedActions.Count), Is.EqualTo(new[] { 1, 0, 1 }));
        Assert.That(handler.CurrentFrame!.Actions, Is.EqualTo(new[] { BmsAction.Key1 }));

        var state = new RulesetInputManagerInputState<BmsAction>(new InputState());
        var receiver = new InputReceiver();
        foreach (var input in inputs) input.Apply(state, receiver);
        Assert.That(receiver.Changes.Select(change => change.Pressed), Is.EqualTo(new BmsAction[][] { [BmsAction.Key1], [], [BmsAction.Key1] }));
        Assert.That(receiver.Changes.Select(change => change.Released), Is.EqualTo(new BmsAction[][] { [], [BmsAction.Key1], [] }));
    }

    [Test]
    public void BackwardSeekRestoresTheFinalInputAtTheDestination()
    {
        var replay = new osu.Game.Replays.Replay
        {
            Frames = [new BmsReplayFrame(0), new BmsReplayFrame(1000, BmsAction.Key1), new BmsReplayFrame(1000), new BmsReplayFrame(1000, BmsAction.Key1), new BmsReplayFrame(2000)],
        };
        using var handler = new BmsFramedReplayInputHandler(replay);

        while (handler.SetFrameFromTime(2000) is { } time && time != 2000)
            handler.CollectPendingInputs([]);
        handler.CollectPendingInputs([]);
        Assert.That(handler.SetFrameFromTime(1000), Is.EqualTo(1000));
        handler.CollectPendingInputs([]);
        Assert.That(handler.SetFrameFromTime(500), Is.EqualTo(500));

        var inputs = new List<IInput>();
        handler.CollectPendingInputs(inputs);

        Assert.That(inputs.OfType<ReplayState<BmsAction>>().Select(state => state.PressedActions.Count), Is.EqualTo(new[] { 0 }));
        Assert.That(handler.CurrentFrame!.Actions, Is.Empty);
        Assert.That(handler.NextFrame!.Time, Is.EqualTo(1000));
    }

    [Test]
    public void RebuildUsesTheFinalTargetAndRestoresTheLastEqualTimeInput()
    {
        var replay = new osu.Game.Replays.Replay
        {
            HasReceivedAllFrames = true,
            Frames = [new BmsReplayFrame(0), new BmsReplayFrame(1000, BmsAction.Key1), new BmsReplayFrame(1000),
                new BmsReplayFrame(1000, BmsAction.Key2), new BmsReplayFrame(2000)],
        };
        using var handler = new BmsFramedReplayInputHandler(replay) { FrameAccuratePlayback = true };
        while (handler.SetFrameFromTime(2000) != 2000)
            handler.CollectPendingInputs([]);
        handler.CollectPendingInputs([]);

        var rebuilds = new List<double>();
        var inputApplied = false;
        handler.ConfigureSeeking(() => 1000, (time, _) => { rebuilds.Add(time); return true; }, () => inputApplied = true);
        Assert.That(handler.SetFrameFromTime(1983), Is.EqualTo(1000));
        var inputs = new List<IInput>();
        handler.CollectPendingInputs(inputs);
        Assert.That(rebuilds, Is.EqualTo(new[] { 1000d }));
        Assert.That(inputs.OfType<ReplayState<BmsAction>>().Single().PressedActions, Is.EqualTo(new[] { BmsAction.Key2 }));
        Assert.That(handler.NextFrame!.Time, Is.EqualTo(2000));
        Assert.That(handler.FrameAccuratePlayback, Is.True);

        foreach (var input in inputs)
            input.Apply(new RulesetInputManagerInputState<BmsAction>(new InputState()), new InputReceiver());
        Assert.That(inputApplied, Is.True);
    }

    [TestCase(16)]
    [TestCase(1000)]
    [TestCase(1500)]
    [TestCase(2500)]
    public void RequestedForwardSeekUsesOneFinalInput(double target)
    {
        var replay = new osu.Game.Replays.Replay
        {
            Frames = [new BmsReplayFrame(0), new BmsReplayFrame(1000, BmsAction.Key1), new BmsReplayFrame(1000),
                new BmsReplayFrame(1000, BmsAction.Key2), new BmsReplayFrame(2000)],
        };
        var stops = new List<double>();
        using var handler = new BmsFramedReplayInputHandler(replay, stops.Add) { FrameAccuratePlayback = true };
        handler.SetFrameFromTime(0);
        handler.CollectPendingInputs([]);
        var seeks = new List<double>();
        var applied = 0;
        handler.ConfigureSeeking(() => target, (time, _) => { seeks.Add(time); return true; }, () => applied++);
        handler.RequestSeek();

        Assert.That(handler.SetFrameFromTime(16), Is.EqualTo(target));
        var inputs = new List<IInput>();
        handler.CollectPendingInputs(inputs);
        Assert.That(inputs.OfType<ReplayState<BmsAction>>().Single().PressedActions,
            Is.EqualTo(target >= 1000 && target < 2000 ? new[] { BmsAction.Key2 } : Array.Empty<BmsAction>()));
        var state = new RulesetInputManagerInputState<BmsAction>(new InputState());
        foreach (var input in inputs) input.Apply(state, new InputReceiver());
        Assert.That(seeks, Is.EqualTo(new[] { target }));
        Assert.That(applied, Is.EqualTo(1));
        Assert.That(stops, Is.Empty, "The silent simulation already settles terminal holds.");
        Assert.That(handler.FrameAccuratePlayback, Is.True);

        Assert.That(handler.SetFrameFromTime(target), Is.EqualTo(target));
        handler.CollectPendingInputs([]);
        Assert.That(seeks, Has.Count.EqualTo(1), "A seek request is consumed once.");
    }

    [TestCase(false)]
    [TestCase(true)]
    public void ForwardSeekReportsTheLastDeliveredEqualTimeFrame(bool deliveredRelease)
    {
        var replay = new osu.Game.Replays.Replay
        {
            HasReceivedAllFrames = true,
            Frames = [new BmsReplayFrame(0), new BmsReplayFrame(1000, BmsAction.Key1), new BmsReplayFrame(1000), new BmsReplayFrame(2000)],
        };
        using var handler = new BmsFramedReplayInputHandler(replay) { Cadence = new RhythmEngine.Hosting.ReplayCadence(0, 16) };
        var inputs = new List<IInput>();
        var state = new RulesetInputManagerInputState<BmsAction>(new InputState());
        var receiver = new InputReceiver();
        advance(0);
        for (var time = 16; time < 1000; time += 16)
            advance(time);
        advance(1000);
        Assert.That(receiver.States.Last(), Is.EqualTo(new[] { BmsAction.Key1 }));
        if (deliveredRelease)
            advance(1000);

        var continuations = new List<BmsReplayPosition?>();
        handler.ConfigureSeeking(() => 1500, (_, position) => { continuations.Add(position); return true; }, () => { });
        handler.RequestSeek();
        advance(1500);

        Assert.That(continuations, Is.EqualTo(new BmsReplayPosition?[] { new(1000, (BmsReplayFrame)replay.Frames[deliveredRelease ? 2 : 1]) }));
        Assert.That(receiver.States.Last(), Is.Empty);

        void advance(double time)
        {
            Assert.That(handler.SetFrameFromTime(time), Is.EqualTo(time));
            inputs.Clear();
            handler.CollectPendingInputs(inputs);
            foreach (var input in inputs)
                input.Apply(state, receiver);
        }
    }

    [Test]
    public void OrdinaryPlaybackKeepsFrameStepping()
    {
        using var handler = new BmsFramedReplayInputHandler(new osu.Game.Replays.Replay
        {
            Frames = [new BmsReplayFrame(0), new BmsReplayFrame(1000, BmsAction.Key1), new BmsReplayFrame(2000)],
        });
        handler.SetFrameFromTime(0);
        handler.CollectPendingInputs([]);
        var seeks = 0;
        handler.ConfigureSeeking(() => 2000, (_, _) => { seeks++; return true; }, () => { });

        Assert.That(handler.SetFrameFromTime(16), Is.EqualTo(16));
        Assert.That(seeks, Is.Zero);
    }

    private sealed class InputReceiver : IInputStateChangeHandler
    {
        internal List<BmsAction[]> States { get; } = [];
        internal List<(BmsAction[] Released, BmsAction[] Pressed)> Changes { get; } = [];

        public void HandleInputStateChange(InputStateChangeEvent inputStateChange)
        {
            if (inputStateChange is ReplayStateChangeEvent<BmsAction> replay)
            {
                States.Add(((ReplayState<BmsAction>)replay.Input).PressedActions.ToArray());
                Changes.Add((replay.ReleasedActions, replay.PressedActions));
            }
        }
    }
}
