using System;
using System.Linq;
using RhythmEngine.Profiles.Bms;
using osu.Game.Rulesets.BmsRuleset.Beatmaps;
using osu.Game.Rulesets.BmsRuleset.Beatmaps.Objects;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement;
using osu.Game.Rulesets.Objects;

namespace osu.Game.Rulesets.BmsRuleset.Gameplay.Practice;

public static class BmsPracticeBeatmap
{
    public static (double StartTime, double EndTime) GetTimeBounds(BmsBeatmap beatmap)
    {
        var start = 0d;
        var end = beatmap.HitObjects.Count == 0 ? 0 : double.NegativeInfinity;
        foreach (var note in beatmap.HitObjects)
        {
            start = Math.Min(start, note.StartTime);
            end = Math.Max(end, note.GetEndTime());
        }

        // EndTime is exclusive, including when the final object is a tap.
        end++;
        if (beatmap.TimingMap is { BpmEvents.Count: > 0 } timingMap)
        {
            // A grid-aligned exclusive endpoint must leave the final tap or hold inside its closing measure.
            foreach (var measure in timingMap.Measures)
            {
                var closingTime = timingMap.ProjectPositionToTime(measure.EndPosition);
                if (closingTime >= end)
                {
                    end = closingTime;
                    break;
                }
            }
        }

        return (start, Math.Max(start + 1, end));
    }

    public static int SelectedCount(BmsBeatmap beatmap, BmsPracticeSettings settings)
        => beatmap.HitObjects.Count(note => note is not BmsLandmine and not BmsInvisibleNote && settings.Contains(note.StartTime, beatmap.TimingMap));

    public static BmsBeatmap Create(BmsBeatmap fullBeatmap, BmsPracticeSettings settings)
    {
        if (!settings.IsValidFor(fullBeatmap))
            throw new ArgumentOutOfRangeException(nameof(settings));

        var practice = (BmsBeatmap)fullBeatmap.Clone();
        practice.BeatmapInfo = fullBeatmap.BeatmapInfo.Clone();
        practice.Difficulty = fullBeatmap.Difficulty.Clone();
        practice.BeatmapInfo.Difficulty = fullBeatmap.BeatmapInfo.Difficulty.Clone();
        practice.PracticeEndTime = settings.EndTime;
        practice.HitObjects = [];
        var opportunities = 0;
        var background = fullBeatmap.BackgroundSampleEvents.ToList();
        foreach (var note in fullBeatmap.HitObjects)
        {
            if (note is not BmsInvisibleNote)
                opportunities += BmsProfiles.ScoringParts(BmsEngineChart.KindFor(note)).Length;

            if (settings.Contains(note.StartTime, practice.TimingMap))
                practice.HitObjects.Add(cloneObject(note, practice));
            else if (note is not BmsLandmine and not BmsInvisibleNote)
            {
                background.AddRange(note.GetSamples());
                if (note is BmsLongNote longNote)
                    background.AddRange(longNote.GetTailSamples());
            }
        }

        practice.PracticeFullGaugeOpportunities = opportunities;
        practice.BackgroundSampleEvents = background.OrderBy(sample => sample.Time).ToArray();
        practice.InvisibleNotes = fullBeatmap.InvisibleNotes.Where(note => settings.Contains(note.StartTime, practice.TimingMap))
            .Select(note => note.CreateKeySoundState(practice)).ToArray();

        // This audio-only state never enters HitObjects or the visible invisible-note layer.
        practice.PracticeInitialKeySounds = fullBeatmap.HitObjects.Where(note => note is not BmsLongNote and not BmsLandmine)
            .Concat(fullBeatmap.InvisibleNotes).Where(note => note.StartTime < settings.StartTime && !settings.Contains(note.StartTime, practice.TimingMap) && note.SampleKey.HasValue)
            .OrderBy(note => note.StartTime).ThenBy(note => note is BmsInvisibleNote ? 0 : 1)
            .GroupBy(note => note.Column).Select(column => column.Last().CreateKeySoundState(practice)).ToArray();

        return practice;
    }

    private static BmsHitObject cloneObject(BmsHitObject source, BmsBeatmap beatmap)
    {
        var clone = source.CloneForConversion();
        clone.Beatmap = beatmap;
        clone.ApplyDefaults(beatmap.ControlPointInfo, beatmap.Difficulty);
        return clone;
    }
}
