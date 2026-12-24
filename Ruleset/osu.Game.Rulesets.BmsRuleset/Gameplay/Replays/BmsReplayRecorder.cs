using System.Collections.Generic;
using System.Linq;
using osu.Game.Replays;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Configuration;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement;
using osu.Game.Rulesets.BmsRuleset.IO.Input;
using osu.Game.Rulesets.UI;
using osu.Game.Scoring;
using osu.Game.Screens.Play;
using EngineTime = RhythmEngine.Core.Time;

#if DEV_CAPTURE_INPUT
using System;
using System.Threading;
using osu.Framework.Allocation;
using osu.Framework.Platform;
#endif

namespace osu.Game.Rulesets.BmsRuleset.Gameplay.Replays;

public partial class BmsReplayRecorder(
    Score score,
    BmsJudgementAlgorithm algorithm = BmsJudgementAlgorithm.Combo) : ReplayRecorder
{
    /// <summary>Live input archive owned by this attempt.</summary>
    private readonly Replay replay = score.Replay;
    /// <summary>Reusable idle endpoint, null until the first idle interval.</summary>
    private BmsReplayFrame? terminal;
    /// <summary>Physical and generated keys held now, in dispatch order, including during a rewind.</summary>
    private readonly List<BmsAction> held = [];
    /// <summary>Whether recorded and live holds must be reconciled on the next forward frame.</summary>
    private bool rewinding;

#if DEV_CAPTURE_INPUT
    private readonly Guid scoreId = score.ScoreInfo.ID;
    private BmsSdlInputTrace? inputTrace;

    [BackgroundDependencyLoader(true)]
    private void load(GameHost? host, Storage? storage)
    {
        if (host?.Window is { } window && storage != null && Clock is IGameplayClock gameplayClock)
            inputTrace = BmsSdlInputTrace.TryCreate(window, gameplayClock, storage, scoreId);
    }

    protected override void LoadComplete()
    {
        base.LoadComplete();
        inputTrace?.Start();
    }

    public override double LifetimeEnd
    {
        get => base.LifetimeEnd;
        set
        {
            base.LifetimeEnd = value;
            // SetRecordTarget(null) expires the recorder before the framework disposes it.
            if (value < double.MaxValue)
                finishInputTrace();
        }
    }

    protected override void Dispose(bool isDisposing)
    {
        if (isDisposing)
            finishInputTrace();

        base.Dispose(isDisposing);
    }

    private void finishInputTrace()
    {
        Interlocked.Exchange(ref inputTrace, null)?.Finish();
    }
#endif

    protected override void Update()
    {
        base.Update();
        RecordFrame(false);
    }

    public override void RecordFrame(bool important)
    {
        var tick = EngineTime.FromMilliseconds(Time.Current);
        var time = EngineTime.ToMilliseconds(tick);
        removeTerminal();
        if (Clock is IGameplayClock { IsRewinding: true })
        {
            rewinding = true;
            // Discard the abandoned future but keep all operations at the destination tick.
            while (replay.Frames.Count > 0 && replay.Frames[^1].Time > time)
                replay.Frames.RemoveAt(replay.Frames.Count - 1);
        }
        else if (replay.Frames.Count == 0)
            append(tick);

        if (replay.Frames.LastOrDefault() is BmsReplayFrame last && last.Time < time)
        {
            // One mutable endpoint preserves early termination without accumulating idle samples.
            terminal ??= new BmsReplayFrame();
            terminal.Time = time;
            terminal.Actions.Clear();
            terminal.Actions.AddRange(last.Actions);
            replay.Frames.Add(terminal);
        }
    }

    internal void RecordAction(long tick, BmsAction action, bool down)
    {
        if (down)
            held.Add(action);
        else if (!held.Remove(action))
            return;

        if (Clock is IGameplayClock { IsRewinding: true })
            return;

        removeTerminal();
        append(tick);
    }

    internal void ResumeAfterRewind(BmsJudgementEngine engine)
    {
        if (!rewinding || Clock is IGameplayClock { IsRewinding: true })
            return;

        rewinding = false;
        removeTerminal();
        var previous = (replay.Frames.LastOrDefault() as BmsReplayFrame)?.Actions ?? [];
        if (previous.Count == held.Count && previous.All(held.Contains))
            return;

        var time = EngineTime.FromMilliseconds(Time.Current);
        foreach (var action in previous)
        {
            if (!held.Contains(action))
                engine.QueueAction(time, action, false);
        }

        foreach (var action in held)
        {
            if (!previous.Contains(action))
                engine.QueueAction(time, action, true);
        }

        append(time);
    }

    private void removeTerminal()
    {
        if (terminal != null && ReferenceEquals(replay.Frames.LastOrDefault(), terminal))
            replay.Frames.RemoveAt(replay.Frames.Count - 1);
    }

    private void append(long time)
    {
        var frame = new BmsReplayFrame(EngineTime.ToMilliseconds(time), held.ToArray())
        {
            Algorithm = replay.Frames.Count == 0 ? algorithm : BmsJudgementAlgorithm.Combo,
        };
        replay.Frames.Add(frame);
#if DEV_CAPTURE_INPUT
        inputTrace?.RecordReplayFrame(frame);
#endif
    }
}
