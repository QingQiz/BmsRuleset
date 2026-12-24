using System;
using System.Text.Json.Serialization;
using osu.Game.Rulesets.BmsRuleset.Beatmaps;
using osu.Game.Rulesets.BmsRuleset.BmsParser;

namespace osu.Game.Rulesets.BmsRuleset.Gameplay.Practice;

public sealed record BmsPracticeSettings
{
    /// <summary>The largest selectable lead-in in seconds.</summary>
    internal const int MAX_LEAD_IN_SECONDS = 5;

    /// <summary>The inclusive selection start in beatmap milliseconds.</summary>
    public double StartTime { get; init; }

    /// <summary>The exclusive selection end in beatmap milliseconds.</summary>
    public double EndTime { get; init; }

    /// <summary>Whether completed attempts repeat automatically.</summary>
    public bool SkipResults { get; init; }

    /// <summary>The countdown duration before automatic repeat playback, in real seconds. Zero starts playback as soon as it is ready.</summary>
    public int CountIn { get; init; } = 3;

    /// <summary>The playback time before the first selected playable object, in real seconds. Zero starts at the object.</summary>
    public int LeadIn { get; init; } = 1;

    /// <summary>The lead-in duration in real milliseconds.</summary>
    internal double LeadInMilliseconds => LeadIn * 1000.0;

    // Grid projection and note offsets can round the same musical position differently.
    // Resolve that noise consistently at both boundaries while keeping the end exclusive.
    public bool Contains(double time, BmsTimingMap? timing)
    {
        // Integer timestamps can lose the grid's fractional millisecond.
        // Compare them in the same millisecond cells while preserving fractional authoring.
        if (timing?.UsesMillisecondCells == true && time == Math.Truncate(time))
            return time >= Math.Floor(StartTime + BmsTimingMap.GRID_EPSILON) && time < Math.Floor(EndTime + BmsTimingMap.GRID_EPSILON);

        return time >= StartTime - BmsTimingMap.GRID_EPSILON && time < EndTime - BmsTimingMap.GRID_EPSILON;
    }

    [JsonIgnore]
    public bool IsValid => double.IsFinite(StartTime) && double.IsFinite(EndTime)
                           && StartTime < EndTime && CountIn is >= 0 and <= 5 && LeadIn is >= 0 and <= MAX_LEAD_IN_SECONDS;

    public bool IsValidFor(BmsBeatmap beatmap)
    {
        var bounds = BmsPracticeBeatmap.GetTimeBounds(beatmap);
        return IsWithin(bounds.StartTime, bounds.EndTime) && BmsPracticeBeatmap.SelectedCount(beatmap, this) > 0;
    }

    internal bool IsWithin(double minimum, double maximum) => IsValid && StartTime >= minimum && EndTime <= maximum;

    public static BmsPracticeSettings CreateDefault(BmsBeatmap beatmap)
    {
        var bounds = BmsPracticeBeatmap.GetTimeBounds(beatmap);
        return new BmsPracticeSettings { StartTime = bounds.StartTime, EndTime = bounds.EndTime };
    }
}
