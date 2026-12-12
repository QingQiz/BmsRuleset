using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using osu.Framework.Audio;

namespace osu.Game.Rulesets.BmsRuleset.Media.Audio.Preview;

public sealed partial class BmsPreviewTrack
{
    private readonly string? basePath;
    private readonly AudioManager audioManager;
    private readonly CancellationTokenSource timelineCancellation = new();
    private readonly IReadOnlyList<Func<CancellationToken, BmsEventPreviewTimeline>> timelineSources;

    private Task<BmsEventPreviewPlayback> preparationTask;
    private BmsEventPreviewPlayback? playback;
    private double? pendingPreviewPosition;
    private bool previewStartPending;
    private int timelineSourceIndex;

    private bool isLengthFinal => playback?.IsLengthFinal == true;

    /// <summary>
    /// Gameplay uses this track only as a clock; BMS audio is driven by chart events elsewhere.
    /// </summary>
    private void changePlaybackMode(BmsPreviewTrackPlaybackMode mode)
    {
        EnqueueAction(() =>
        {
            if (mode == BmsPreviewTrackPlaybackMode.Preview)
                playback?.EnterPreview(CurrentTime);
            else
            {
                var startClock = previewStartPending;
                previewStartPending = false;
                pendingPreviewPosition = null;
                playback?.ExitPreview();

                if (startClock)
                    startClockWhenReady();
            }
        });
    }

    internal BmsPreviewTrack(
        IReadOnlyList<Func<CancellationToken, BmsEventPreviewTimeline>> timelineSources,
        string? basePath,
        AudioManager audioManager)
        : base("bms-preview")
    {
        if (timelineSources.Count == 0)
            throw new ArgumentException(@"At least one preview timeline source is required.", nameof(timelineSources));

        this.basePath = basePath;
        this.audioManager = audioManager;
        this.timelineSources = timelineSources;
        // The framework adjusts the track but cannot advance the standalone song clock.
        AggregateFrequency.ValueChanged += _ => updateClockRate();
        AggregateTempo.ValueChanged += _ => updateClockRate();
        updateClockRate();
        Length = BmsEventPreviewTimeline.DEFAULT_LENGTH;
        preparationTask = prepareTimelineSource();
    }

    protected override void UpdateState()
    {
        consumeTimeline();
        base.UpdateState();
        updateRestoreFade();
        updateSeekFade();
        checkCompletion();

        var previewMode = PlaybackMode == BmsPreviewTrackPlaybackMode.Preview;
        var shouldUpdatePlayback = previewMode && (IsRunning || previewStartPending);
        var requireDueAudioReady = previewStartPending || restoreFadePhase == RestoreFadePhase.WaitingForAudio || seekFadePhase == SeekFadePhase.WaitingForAudio;
        var startState = shouldUpdatePlayback
            ? playback?.Update(CurrentTime, requireDueAudioReady) ?? BmsPreviewPlaybackStartState.Waiting
            : BmsPreviewPlaybackStartState.Waiting;

        if (startState == BmsPreviewPlaybackStartState.InitialAudioUnavailable && advanceToNextTimelineSource())
            return;

        if (playback != null)
        {
            Length = playback.Length;

            if (tryResolvePendingRestorePosition())
                startState = playback.Update(CurrentTime, requireDueAudioReady);
        }

        if (startState == BmsPreviewPlaybackStartState.Waiting)
            return;

        beginPendingFades();
        if (previewStartPending)
        {
            previewStartPending = false;
            // Starting the preview clock earlier would collapse every event elapsed during the first sample load.
            startClockWhenReady();
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (!IsDisposed)
        {
            timelineCancellation.Cancel();

            // A switch may dispose the track before preparation completes. That task owns the
            // unpublished session until it can hand it to the audio thread, so reclaim it there.
            if (playback == null)
            {
                _ = preparationTask.ContinueWith(task =>
                {
                    if (task.Status == TaskStatus.RanToCompletion)
                        task.Result.Dispose();
                    else
                        _ = task.Exception;
                },
                CancellationToken.None,
                TaskContinuationOptions.None,
                TaskScheduler.Default);
            }

            timelineCancellation.Dispose();
            playback?.Dispose();
            lock (clock) clock.Stop();
        }

        base.Dispose(disposing);
    }

    private void consumeTimeline()
    {
        if (playback != null || !preparationTask.IsCompleted)
            return;

        try
        {
            playback = preparationTask.GetAwaiter().GetResult();
        }
        catch (OperationCanceledException) when (IsDisposed)
        {
            return;
        }
        catch (Exception exception)
        {
            BmsLogger.Error(exception, "Failed to prepare BMS event preview playback.");
            playback = new BmsEventPreviewPlayback(this, new BmsEventPreviewTimeline([], BmsEventPreviewTimeline.DEFAULT_LENGTH), null, audioManager,
                timelineCancellation.Token);
        }

        activatePlayback();
    }

    private bool advanceToNextTimelineSource()
    {
        if (timelineSourceIndex + 1 >= timelineSources.Count)
            return false;

        playback?.Dispose();
        playback = null;
        timelineSourceIndex++;
        Length = BmsEventPreviewTimeline.DEFAULT_LENGTH;
        pendingPreviewPosition = CurrentTime;
        preparationTask = prepareTimelineSource();
        return true;
    }

    private Task<BmsEventPreviewPlayback> prepareTimelineSource()
    {
        var token = timelineCancellation.Token;
        var source = timelineSources[timelineSourceIndex];
        return Task.Run(() =>
        {
            var timeline = source(token);
            token.ThrowIfCancellationRequested();
            return new BmsEventPreviewPlayback(this, timeline, basePath, audioManager, token);
        }, token);
    }

    private void activatePlayback()
    {
        Length = playback!.Length;
        var restorePositionResolved = tryResolvePendingRestorePosition();
        var activationPosition = restorePositionResolved ? CurrentTime : pendingPreviewPosition ?? CurrentTime;
        pendingPreviewPosition = null;

        if (!restorePositionResolved)
            playback.Seek(activationPosition, PlaybackMode == BmsPreviewTrackPlaybackMode.Preview);

        if ((IsRunning || previewStartPending) && PlaybackMode == BmsPreviewTrackPlaybackMode.Preview)
            playback.Start(activationPosition);
    }
}
