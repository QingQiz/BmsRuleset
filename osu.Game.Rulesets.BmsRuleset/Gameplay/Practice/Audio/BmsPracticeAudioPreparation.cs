using System;
using System.Collections.Generic;
using System.Linq;
using osu.Game.Rulesets.BmsRuleset.Media.Audio.Samples;

namespace osu.Game.Rulesets.BmsRuleset.Gameplay.Practice.Audio;

internal sealed class BmsPracticeAudioPreparation
{
    /// <summary>Latest resumable trigger for each sample at the target, in reverse trigger order.</summary>
    private readonly List<BmsSampleUsage> latest;

    /// <summary>Usages still eligible to play after the target.</summary>
    private readonly List<BmsSampleUsage> future = [];

    /// <summary>Chart time in milliseconds at which playback will resume.</summary>
    private readonly double targetTime;

    internal BmsPracticeAudioPreparation(IEnumerable<BmsSampleUsage> usages, double targetTime)
    {
        this.targetTime = targetTime;
        var latestBySample = new Dictionary<int, (BmsSampleUsage Usage, int Index)>();
        var index = 0;
        foreach (var usage in usages)
        {
            if (usage.ResumeAfterSeek ? usage.Time > targetTime : usage.LatestTriggerTime >= targetTime)
                future.Add(usage);
            else if (usage.ResumeAfterSeek && usage.Time <= targetTime
                     && (!latestBySample.TryGetValue(usage.SampleKey, out var prior) || prior.Usage.Time <= usage.Time))
                latestBySample[usage.SampleKey] = (usage, index);

            index++;
        }

        // Ties retain the authored trigger precedence used by background seek recovery.
        latest = latestBySample.Values.OrderByDescending(entry => entry.Usage.Time).ThenByDescending(entry => entry.Index)
            .Select(entry => entry.Usage).ToList();
    }

    internal Dictionary<int, string> GetDurationResources(Func<int, string?> resolve)
    {
        var resources = new Dictionary<int, string>();
        foreach (var usage in latest)
        {
            if (resolve(usage.SampleKey) is { } resource)
                resources.Add(usage.SampleKey, resource);
        }

        return resources;
    }

    internal (BmsSampleUsage[] Usages, Dictionary<int, double> Offsets, Dictionary<int, double> KnownLengths)
        Complete(IReadOnlyDictionary<int, BmsSampleDuration> durations)
    {
        var offsets = new Dictionary<int, double>();
        var lengths = new Dictionary<int, double>();
        var resumable = new List<BmsSampleUsage>();
        foreach (var usage in latest)
        {
            var offset = targetTime - usage.Time;
            if (durations.TryGetValue(usage.SampleKey, out var duration))
            {
                if (duration.State == BmsSampleDurationState.Failed)
                    continue;
                if (duration.State == BmsSampleDurationState.Known)
                {
                    lengths.Add(usage.SampleKey, duration.Milliseconds);
                    if (offset >= duration.Milliseconds)
                        continue;
                }
            }

            // An unknown duration remains eligible until PCM preparation can resolve it.
            offsets.Add(usage.SampleKey, offset);
            resumable.Add(usage);
        }

        return ([.. future, .. resumable], offsets, lengths);
    }
}
