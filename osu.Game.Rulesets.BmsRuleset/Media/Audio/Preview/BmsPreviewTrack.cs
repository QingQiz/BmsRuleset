using System;
using System.Diagnostics;
using System.Threading.Tasks;
using osu.Framework.Audio;
using osu.Framework.Audio.Track;
using osu.Framework.Bindables;
using osu.Framework.Extensions;
using osu.Framework.Timing;

namespace osu.Game.Rulesets.BmsRuleset.Media.Audio.Preview;

public enum BmsPreviewTrackPlaybackMode
{
    Preview,
    GameplayClockOnly,
}

public sealed partial class BmsPreviewTrack : Track, IAdjustableAudioComponent
{
    private const double restore_fade_duration = 2_500;
    private const double seek_fade_out_duration = 20;
    private const double seek_fade_in_duration = 50;

    private readonly BindableDouble restoreFadeVolume = new(1);
    private readonly BindableDouble seekFadeVolume = new(1);

    private readonly StopwatchClock clock = new();

    private double seekOffset;
    private double? unresolvedRestorePosition;

    private long restoreFadeStart;
    private RestoreFadePhase restoreFadePhase;

    /// <summary>Latest seek target in milliseconds and whether it was in bounds, or null outside a pending seek.</summary>
    private (double Position, bool Success)? pendingSeek;
    private long seekFadeStart;
    private double seekFadeStartVolume = 1;
    private SeekFadePhase seekFadePhase;

    public override bool IsRunning
    {
        get
        {
            lock (clock) return clock.IsRunning;
        }
    }

    public override bool IsDummyDevice => false;

    public override double CurrentTime
    {
        get
        {
            lock (clock)
            {
                var time = seekOffset + clock.CurrentTime;
                return PlaybackMode == BmsPreviewTrackPlaybackMode.GameplayClockOnly || !isLengthFinal ? time : Math.Min(Length, time);
            }
        }
    }

    public BmsPreviewTrackPlaybackMode PlaybackMode
    {
        get;
        set
        {
            if (field == value)
                return;

            field = value;
            changePlaybackMode(value);
        }
    }

    internal double PreviewPlaybackGain => PlaybackMode == BmsPreviewTrackPlaybackMode.Preview
        ? AggregateVolume.Value * restoreFadeVolume.Value * seekFadeVolume.Value
        : 0;

    public override void Start() => StartAsync().WaitSafely();

    public override Task StartAsync() => EnqueueAction(startInternal);

    public override void Stop() => StopAsync().WaitSafely();

    public override Task StopAsync() => EnqueueAction(stopInternal);

    public override bool Seek(double seek) => SeekAsync(seek).GetResultSafely();

    public override async Task<bool> SeekAsync(double seek)
    {
        var clamped = PlaybackMode == BmsPreviewTrackPlaybackMode.GameplayClockOnly
            ? Math.Max(0, seek)
            : Math.Clamp(seek, 0, Length);
        var success = clamped == seek;
        await EnqueueAction(() =>
        {
            unresolvedRestorePosition = null;
            requestSeek(clamped, success);
        }).ConfigureAwait(false);
        return success;
    }

    public override void Reset() => EnqueueAction(() =>
    {
        cancelSeekFade();
        cancelRestoreFade();
        unresolvedRestorePosition = null;
        lock (clock) clock.Reset();
        seekOffset = 0;
        previewStartPending = false;
        pendingPreviewPosition = null;
        playback?.Reset();
        base.Reset();
    }).WaitSafely();

    internal void RestorePreview(double? gameplayTime)
    {
        EnqueueAction(() =>
        {
            cancelSeekFade();

            if (gameplayTime is { } time)
            {
                var target = isLengthFinal ? Math.Clamp(time, 0, Length) : Math.Max(0, time);

                if (!isLengthFinal)
                    unresolvedRestorePosition = target;

                seekInternal(target, target == time);
            }
            else if (!isLengthFinal)
                unresolvedRestorePosition = CurrentTime;

            PlaybackMode = BmsPreviewTrackPlaybackMode.Preview;
            Volume.Value = 1;

            if (isLengthFinal && CurrentTime >= Length)
                seekInternal(0, true);

            restoreFadeVolume.Value = 0;
            restoreFadePhase = RestoreFadePhase.WaitingForAudio;
            startInternal();
        }).WaitSafely();
    }

    private void checkCompletion()
    {
        if (PlaybackMode == BmsPreviewTrackPlaybackMode.GameplayClockOnly || !isLengthFinal)
            return;

        lock (clock)
        {
            if (!clock.IsRunning || CurrentTime < Length)
                return;

            if (Looping)
                Restart();
            else
            {
                Stop();
                RaiseCompleted();
            }
        }
    }

    private void startClockWhenReady()
    {
        lock (clock) clock.Start();
    }

    private void beginPendingFades()
    {
        if (restoreFadePhase == RestoreFadePhase.WaitingForAudio)
        {
            restoreFadeStart = Stopwatch.GetTimestamp();
            restoreFadePhase = RestoreFadePhase.FadingIn;
        }

        if (seekFadePhase == SeekFadePhase.WaitingForAudio)
        {
            seekFadeStart = Stopwatch.GetTimestamp();
            seekFadePhase = SeekFadePhase.FadingIn;
        }
    }

    private bool tryResolvePendingRestorePosition()
    {
        if (!isLengthFinal || unresolvedRestorePosition is not { } requestedPosition)
            return false;

        unresolvedRestorePosition = null;
        var target = requestedPosition >= Length ? 0 : requestedPosition;
        seekInternal(target, true);
        return true;
    }

    /// <summary>
    /// Binds non-global adjustments to this logical preview owner.
    /// </summary>
    /// <remarks>
    /// The framework base method is non-virtual. Callers that require AudioManager filtering must use
    /// the <see cref="BmsPreviewTrack"/> or <see cref="IAdjustableAudioComponent"/> static type, as the
    /// framework audio collection and drawable wrapper paths do.
    /// </remarks>
    public new void BindAdjustments(IAggregateAudioAdjustment component)
    {
        // The PCM mixer follows AudioManager aggregate gain directly, while wrapper and mod adjustments
        // must remain on the logical owner so they can be mirrored without double-applying globals.
        if (!ReferenceEquals(component, audioManager))
            base.BindAdjustments(component);
    }

    /// <summary>
    /// Unbinds non-global adjustments from this logical preview owner.
    /// </summary>
    /// <remarks>
    /// This has the same static dispatch requirement as <see cref="BindAdjustments"/>.
    /// </remarks>
    public new void UnbindAdjustments(IAggregateAudioAdjustment component)
    {
        if (!ReferenceEquals(component, audioManager))
            base.UnbindAdjustments(component);
    }

    void IAdjustableAudioComponent.BindAdjustments(IAggregateAudioAdjustment component) => BindAdjustments(component);

    void IAdjustableAudioComponent.UnbindAdjustments(IAggregateAudioAdjustment component) => UnbindAdjustments(component);

    private void updateRestoreFade()
    {
        if (restoreFadePhase != RestoreFadePhase.FadingIn)
            return;

        var progress = Stopwatch.GetElapsedTime(restoreFadeStart).TotalMilliseconds / restore_fade_duration;
        restoreFadeVolume.Value = Math.Min(1, progress);
        if (progress >= 1)
            restoreFadePhase = RestoreFadePhase.None;
    }

    private void updateClockRate()
    {
        lock (clock)
            clock.Rate = Rate;
    }

    private void startInternal()
    {
        consumeTimeline();

        if (Length == 0 || (PlaybackMode == BmsPreviewTrackPlaybackMode.Preview && isLengthFinal && CurrentTime >= Length))
            return;

        if (PlaybackMode == BmsPreviewTrackPlaybackMode.GameplayClockOnly)
        {
            startClockWhenReady();
            return;
        }

        if (!IsRunning)
            previewStartPending = true;

        if (playback != null)
            playback.Start(CurrentTime);
        else
            pendingPreviewPosition = CurrentTime;
    }

    private void stopInternal()
    {
        performPendingSeek();

        lock (clock) clock.Stop();
        previewStartPending = false;
        pendingPreviewPosition = null;
        playback?.Stop();
        cancelSeekFade();
    }

    private void requestSeek(double seek, bool success)
    {
        if (PlaybackMode != BmsPreviewTrackPlaybackMode.Preview || !IsRunning)
        {
            cancelSeekFade();
            cancelRestoreFade();
            seekInternal(seek, success);
            return;
        }

        pendingSeek = (seek, success);

        if (seekFadePhase == SeekFadePhase.FadingOut)
            return;

        if (seekFadeVolume.Value <= 0)
        {
            performPendingSeek();
            return;
        }

        seekFadeStartVolume = seekFadeVolume.Value;
        seekFadeStart = Stopwatch.GetTimestamp();
        seekFadePhase = SeekFadePhase.FadingOut;
    }

    private void updateSeekFade()
    {
        if (PlaybackMode != BmsPreviewTrackPlaybackMode.Preview && seekFadePhase != SeekFadePhase.None)
        {
            performPendingSeek();
            cancelSeekFade();
            return;
        }

        switch (seekFadePhase)
        {
            case SeekFadePhase.FadingOut:
            {
                var progress = Stopwatch.GetElapsedTime(seekFadeStart).TotalMilliseconds / seek_fade_out_duration;
                seekFadeVolume.Value = seekFadeStartVolume * Math.Max(0, 1 - progress);

                if (progress >= 1)
                    performPendingSeek();

                break;
            }

            case SeekFadePhase.FadingIn:
            {
                var progress = Stopwatch.GetElapsedTime(seekFadeStart).TotalMilliseconds / seek_fade_in_duration;
                seekFadeVolume.Value = Math.Min(1, progress);

                if (progress >= 1)
                    seekFadePhase = SeekFadePhase.None;

                break;
            }
        }
    }

    private void performPendingSeek()
    {
        if (pendingSeek is not { } seek)
            return;

        pendingSeek = null;
        seekFadeVolume.Value = 0;
        cancelRestoreFade();
        seekInternal(seek.Position, seek.Success);
        seekFadePhase = SeekFadePhase.WaitingForAudio;
    }

    private void cancelSeekFade()
    {
        pendingSeek = null;
        seekFadePhase = SeekFadePhase.None;
        seekFadeVolume.Value = 1;
    }

    private void cancelRestoreFade()
    {
        restoreFadePhase = RestoreFadePhase.None;
        restoreFadeVolume.Value = 1;
    }

    private void seekInternal(double seek, bool success)
    {
        seekOffset = seek;
        var wasRunning = IsRunning;

        lock (clock)
        {
            if (success && wasRunning)
                clock.Restart();
            else
                clock.Reset();
        }

        if (playback != null)
            playback.Seek(seek, PlaybackMode == BmsPreviewTrackPlaybackMode.Preview);
        else if ((wasRunning || previewStartPending) && PlaybackMode == BmsPreviewTrackPlaybackMode.Preview)
            pendingPreviewPosition = seek;
    }

    private enum RestoreFadePhase
    {
        None,
        WaitingForAudio,
        FadingIn,
    }

    private enum SeekFadePhase
    {
        None,
        FadingOut,
        WaitingForAudio,
        FadingIn,
    }
}
