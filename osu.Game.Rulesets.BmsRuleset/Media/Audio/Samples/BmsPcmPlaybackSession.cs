using System;
using System.Collections.Generic;
using System.Threading;
using osu.Framework.Audio;
using osu.Framework.Audio.Mixing;
using osu.Game.Rulesets.BmsRuleset.Media.Audio.Mixing.Pcm;
using osu.Game.Rulesets.BmsRuleset.Media.Audio.Native;

namespace osu.Game.Rulesets.BmsRuleset.Media.Audio.Samples;

/// <summary>
///     Owns a PCM playback backend and its native audio bridge.
/// </summary>
/// <remarks>
///     Gameplay and preview have different lifecycle facades but share the same backend ownership.
/// </remarks>
internal sealed class BmsPcmPlaybackSession : IDisposable
{
    private readonly IReadOnlyDictionary<int, BmsSampleDefinition> sampleDefinitions;
    private readonly string? basePath;
    private readonly double rate;
    private readonly IEnumerable<BmsSampleUsage>? sampleUsages;
    private readonly AudioManager audioManager;
    private readonly Func<double> currentTime;
    /// <summary>Gameplay or preview gain before global volume, with unity at 1.</summary>
    private readonly Func<double> localGain;

    private BmsPcmVoiceMixer? pcmMixer;
    private BmsBassMixerBridge? pcmBridge;
    private bool disposed;

    internal BmsPcmPlaybackSession(
        IReadOnlyDictionary<int, BmsSampleDefinition> sampleDefinitions,
        string? basePath,
        double rate,
        IEnumerable<BmsSampleUsage>? sampleUsages,
        AudioManager audioManager,
        Func<double> currentTime,
        Func<double> localGain)
    {
        this.sampleDefinitions = sampleDefinitions;
        this.basePath = basePath;
        this.rate = rate;
        this.sampleUsages = sampleUsages;
        this.audioManager = audioManager;
        this.currentTime = currentTime;
        this.localGain = localGain;
    }

    internal bool IsInitialised => Controller?.IsInitialised == true;

    internal BmsPcmPlaybackController? Controller { get; private set; }

    internal int ActiveVoiceCount => pcmMixer?.ActiveVoiceCount ?? 0;

    private AudioMixer? outputMixer;

    internal void Initialise(CancellationToken cancellationToken, double chartTime, bool waitForInitialAssets = true,
                             IReadOnlyDictionary<int, double>? knownLengths = null)
    {
        BmsPcmMixerPatcher.InstallOnce();

        if (!BmsPcmMixerPatcher.IsInstalled)
            return;

        outputMixer = audioManager.CreateAudioMixer(BmsPcmMixerPatcher.MIXER_IDENTIFIER);
        pcmMixer = new BmsPcmVoiceMixer();
        pcmBridge = new BmsBassMixerBridge(outputMixer, pcmMixer);
        Controller = new BmsPcmPlaybackController(
            sampleDefinitions,
            basePath,
            rate,
            sampleUsages,
            // Background binding can miss the final focus fade between copying and subscribing.
            // Read both sources when submitting gain, outside the native render callback.
            () => audioManager.AggregateVolume.Value * localGain(),
            currentTime,
            pcmMixer);
        Controller.Initialise(cancellationToken, chartTime, waitForInitialAssets, knownLengths);
        pcmBridge.EnsureAttached();
    }

    internal void Update(double chartTime)
    {
        pcmBridge?.EnsureAttached();
        Controller?.Update(chartTime);
    }

    public void Dispose()
    {
        if (disposed)
            return;

        disposed = true;
        Controller?.Dispose();
        Controller = null;
        pcmBridge?.Dispose();
        pcmBridge = null;
        pcmMixer = null;
        outputMixer?.Dispose();
        outputMixer = null;
    }
}
