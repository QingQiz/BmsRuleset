using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using osu.Game.Rulesets.BmsRuleset.Beatmaps;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement;
using osu.Game.Rulesets.BmsRuleset.IO.ResourceStore;
using osu.Game.Rulesets.BmsRuleset.Media.Audio.Samples;
using osu.Game.Rulesets.BmsRuleset.UI.Gameplay;
using osu.Game.Rulesets.Mods;

namespace osu.Game.Rulesets.BmsRuleset.Gameplay.Practice.Audio;

internal partial class BmsPracticeSamplePlayback(BmsBeatmap beatmap, IReadOnlyList<Mod> mods, BmsEngineChart compiled)
    : BmsSamplePlayback(beatmap.SampleDefinitions, BmsGameplayAudioController.ResolveBeatmapSource(beatmap),
        BmsGameplayAudioController.GetPlaybackRate(mods))
{
    private Task<BmsPcmPlaybackSession?>? preparation;

    internal bool IsPreparationSuccessful => preparation?.IsCompletedSuccessfully == true;

    internal override void LoadSamples(CancellationToken cancellationToken)
    {
        // The actual preroll time depends on the loaded playfield and skin. Resolve it before
        // starting any historical PCM decoding, including when a sample is reused much later.
    }

    internal Task PrepareAsync(double targetTime, BmsSampleDurationCache durations, CancellationToken cancellationToken)
        => preparation = Task.Run(async () =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            var plan = new BmsPracticeAudioPreparation(BmsGameplayAudioController.GetSampleUsages(beatmap, compiled), targetTime);
            using var store = new BmsAudioResourceStore(BmsGameplayAudioController.ResolveBeatmapSource(beatmap), cancellationToken);
            var candidates = plan.GetDurationResources(key => beatmap.SampleDefinitions.TryGetValue(key, out var definition)
                && !string.IsNullOrEmpty(definition.Path) ? store.ResolveSamplePath(definition.Path) : null);
            var result = await durations.GetAsync(candidates.Values, cancellationToken).ConfigureAwait(false);
            var (usages, offsets, knownLengths) = plan.Complete(candidates.ToDictionary(pair => pair.Key, pair =>
            {
                var duration = result[pair.Value];
                if (duration.State == BmsSampleDurationState.Failed)
                    return new BmsSampleDuration(BmsSampleDurationState.Unknown);

                return duration.State == BmsSampleDurationState.Known
                    ? duration with { Milliseconds = beatmap.SampleDefinitions[pair.Key].GetLength(duration.Milliseconds) }
                    : duration;
            }));
            cancellationToken.ThrowIfCancellationRequested();

            var prepared = CreatePlaybackSession(usages);
            try
            {
                prepared.Initialise(cancellationToken, targetTime, waitForInitialAssets: false, knownLengths: knownLengths);
                if (prepared.Controller is { } controller)
                {
                    try
                    {
                        await controller.WaitForPreparedSamplesAsync(cancellationToken,
                            offsets).ConfigureAwait(false);
                    }
                    catch (TimeoutException exception)
                    {
                        // Keep the decoder alive so pending playback can recover after contention.
                        BmsLogger.LogAudioFailure("Timed out while preparing BMS practice seek buffers.", exception);
                    }

                    return prepared;
                }

                prepared.Dispose();
                return null;
            }
            catch
            {
                prepared.Dispose();
                throw;
            }
        }, cancellationToken);

    internal void ApplyPreparedSamples()
    {
        var prepared = preparation!.GetAwaiter().GetResult();
        playbackSession?.Dispose();
        playbackSession = prepared;
        preparation = null;
    }

    protected override void Dispose(bool isDisposing)
    {
        // Player cancellation happens before disposal. Join preparation before releasing audio
        // dependencies so a late completion cannot leave an unattached native session alive.
        if (preparation != null)
        {
            try
            {
                preparation.GetAwaiter().GetResult()?.Dispose();
            }
            catch (Exception)
            {
                // The player's preparation continuation reports failures; disposal only joins it.
            }

            preparation = null;
        }

        base.Dispose(isDisposing);
    }
}
