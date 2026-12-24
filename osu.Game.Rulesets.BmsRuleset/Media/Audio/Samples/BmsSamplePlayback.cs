using System;
using System.Collections.Generic;
using System.Threading;
using osu.Framework.Allocation;
using osu.Framework.Audio;
using osu.Framework.Bindables;
using osu.Framework.Graphics;

namespace osu.Game.Rulesets.BmsRuleset.Media.Audio.Samples;

/// <summary>
///     Provides the gameplay-facing sample playback facade.
/// </summary>
/// <remarks>
///     PCM backend ownership lives in <see cref="BmsPcmPlaybackSession"/> so this Component only
///     coordinates gameplay calls with the session lifecycle.
/// </remarks>
public partial class BmsSamplePlayback(
    IReadOnlyDictionary<int, BmsSampleDefinition> sampleDefinitions,
    string? basePath = null,
    double rate = 1.0,
    IEnumerable<BmsSampleUsage>? sampleUsages = null) : Component
{
    /// <summary>Active PCM session, or null until preparation completes or after disposal.</summary>
    private protected BmsPcmPlaybackSession? PlaybackSession;
    private bool gameplayFrameOpen;
    private bool maintainedInFrame;

    /// <summary>Combined master and gameplay gain for background samples and keysounds, with unity at 1.</summary>
    internal readonly AggregateBindable<double> MasterVolume = new((a, b) => a * b, new BindableDouble(1));

    internal void BeginGameplayFrame()
    {
        gameplayFrameOpen = true;
        maintainedInFrame = false;
    }

    internal void EndGameplayFrame() => gameplayFrameOpen = false;

    private BmsPcmPlaybackController? controller => PlaybackSession?.Controller;

    [Resolved]
    private AudioManager audioManager { get; set; } = null!;

    public double MaxSampleLengthMilliseconds => controller?.MaxSampleLengthMilliseconds ?? 0;

    internal bool IsSampleReady(int sampleKey) => controller?.IsSampleReady(sampleKey) == true;

    protected override void Dispose(bool isDisposing)
    {
        PlaybackSession?.Dispose();
        PlaybackSession = null;
        base.Dispose(isDisposing);
    }

    internal double GetSampleLength(int sampleKey) => controller?.GetSampleLength(sampleKey) ?? 0;

    internal bool HasSampleDefinition(int sampleKey) => controller?.HasSampleDefinition(sampleKey) == true;

    internal bool IsPlaybackAvailable => controller != null;

    internal void QueueLivePlay(int sampleKey, int volume = 100, int? owner = null) => controller?.QueueLivePlay(sampleKey, volume, owner);

    internal void ControlLiveVoice(int owner, bool stop, bool muted) => controller?.ControlLiveVoice(owner, stop, muted);

    internal void SubmitLivePlayBatch() => controller?.SubmitLivePlayBatch();

    internal void Play(int sampleKey, int volume = 100, double offset = 0) => controller?.Play(sampleKey, volume, offset);

    internal bool CanSchedule(int sampleKey) => controller?.CanSchedule(sampleKey) == true;

    internal void SchedulePlay(int sampleKey, int volume, double targetTime) =>
        controller?.SchedulePlay(sampleKey, volume, targetTime);

    internal void SetPlaybackBlocked(bool blocked, bool keepExistingVoices = false)
    {
        controller?.SetPlaybackBlocked(blocked, keepExistingVoices);
    }

    internal void ResumeAll()
    {
        controller?.ResumeAll();
    }

    internal void StopAll()
    {
        controller?.StopAll();
    }

    protected override void Update()
    {
        base.Update();

        // Assets are prefetched ten seconds ahead. Walking every lease for each sub-millisecond
        // replay input cannot improve readiness; the outer gameplay update is sufficient.
        if (gameplayFrameOpen && maintainedInFrame)
            return;

        maintainedInFrame = true;

        var now = Time.Current;
        PlaybackSession?.Update(now);
    }

    [BackgroundDependencyLoader]
    private void load(CancellationToken? cancellationToken)
    {
        MasterVolume.AddSource(audioManager.AggregateVolume);
        LoadSamples(cancellationToken ?? CancellationToken.None);
    }

    private protected BmsPcmPlaybackSession CreatePlaybackSession(IEnumerable<BmsSampleUsage>? usages)
        => new(sampleDefinitions, basePath, rate, usages, audioManager, () => Time.Current, MasterVolume.Result);

    internal virtual void LoadSamples(CancellationToken cancellationToken)
    {
        try
        {
            PlaybackSession = CreatePlaybackSession(sampleUsages);
            PlaybackSession.Initialise(cancellationToken, Time.Current);

            if (PlaybackSession.IsInitialised)
                return;
        }
        catch (Exception exception)
        {
            BmsLogger.LogAudioFailure("Failed to initialise BMS PCM playback. Gameplay samples will be unavailable.", exception);
        }

        PlaybackSession?.Dispose();
        PlaybackSession = null;
    }
}
