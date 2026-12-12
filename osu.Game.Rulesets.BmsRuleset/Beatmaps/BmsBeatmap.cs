using System;
using System.Collections.Generic;
using System.Linq;
using osu.Game.Beatmaps;
using osu.Game.Rulesets.BmsRuleset.Beatmaps.Objects;
using osu.Game.Rulesets.BmsRuleset.BmsParser;
using osu.Game.Rulesets.BmsRuleset.Media.Audio.Samples;

namespace osu.Game.Rulesets.BmsRuleset.Beatmaps;

public class BmsBeatmap : Beatmap<BmsHitObject>, IBmsBeatmap
{
    /// <summary>Logical lane count including scratch controls, as defined by the resolved layout.</summary>
    public int TotalColumns => BmsLayout.GetTotalColumns(LayoutVariant);

    /// <summary>Logical input layout. The default value is unspecified until conversion.</summary>
    public BmsLayoutVariant LayoutVariant { get; set; }

    /// <summary>BMS #RANK value: 0=Very Hard, 1=Hard, 2=Normal (default), 3=Easy, 4=Very Easy.</summary>
    public int Rank { get; set; } = 2;

    /// <summary>BMS #DEFEXRANK / #EXRANK percentage (100 = NORMAL), or null when only #RANK is set.</summary>
    public double? ExRank { get; set; }

    /// <summary>
    ///     BMS #TOTAL value: gauge recovery coefficient.
    ///     Null selects the default formula applies.
    /// </summary>
    public double? Total { get; set; }

    public BmsTimingMap? TimingMap { get; set; }

    public IReadOnlyDictionary<int, BmsSampleDefinition> SampleDefinitions { get; set; } = new Dictionary<int, BmsSampleDefinition>();

    public IReadOnlyList<BmsSampleEvent> BackgroundSampleEvents { get; set; } = [];

    public IReadOnlyList<BmsInvisibleNote> InvisibleNotes { get; set; } = [];

    internal IReadOnlyList<BmsInvisibleNote> PracticeInitialKeySounds { get; set; } = [];

    internal int? PracticeFullGaugeOpportunities { get; set; }

    internal double? PracticeEndTime { get; set; }

    public IReadOnlyList<BmsBranchDecision> BranchDecisions { get; set; } = [];

    public BmsTextEvents TextEvents { get; set; } = new(string.Empty, []);

    public BmsBgaTimeline Bga { get; set; } = new(new Dictionary<int, string>(), new Dictionary<int, BmsBgaDefinition>(), [], [], BmsPoorBgaMode.Replace);

    public BmsLongNoteMode LockedLongNoteMode { get; set; }

    public string? PreviewFile { get; set; }

    public string? StageFile { get; set; }

    public string? BackBmp { get; set; }

    public string? Banner { get; set; }

    public override IEnumerable<BeatmapStatistic> GetStatistics()
    {
        var notes = HitObjects.Count(h => h is not BmsLandmine && !isScratch(h));
        var holdNotes = HitObjects.Count(h => h is BmsLongNote && !isScratch(h));
        var scratch = HitObjects.Count(isScratch);
        var mines = HitObjects.Count(h => h is BmsLandmine);
        double total = notes + holdNotes + scratch + mines;
        total = Math.Max(total, 1);

        return filterStatistics([
            new BeatmapStatistic
            {
                Name = "Notes",
                CreateIcon = () => new BeatmapStatisticIcon(BeatmapStatisticsIconType.Circles),
                Content = notes.ToString(),
                BarDisplayLength = perc(notes),
            },
            new BeatmapStatistic
            {
                Name = "Hold Notes",
                CreateIcon = () => new BeatmapStatisticIcon(BeatmapStatisticsIconType.Sliders),
                Content = holdNotes.ToString(),
                BarDisplayLength = perc(holdNotes),
            },
            new BeatmapStatistic
            {
                Name = "Scratches",
                CreateIcon = () => new BeatmapStatisticIcon(BeatmapStatisticsIconType.Spinners),
                Content = scratch.ToString(),
                BarDisplayLength = perc(scratch),
            },
            new BeatmapStatistic
            {
                Name = "Mines",
                CreateIcon = () => new BeatmapStatisticIcon(BeatmapStatisticsIconType.Circles),
                Content = mines.ToString(),
                BarDisplayLength = perc(mines),
            },
        ]);

        bool isScratch(BmsHitObject h) => BmsLayout.IsScratchColumn(h.Column, LayoutVariant);
        float perc(int x) => (float)(x / total);
    }

    private IEnumerable<BeatmapStatistic> filterStatistics(IEnumerable<BeatmapStatistic> statistics)
    {
        return statistics.Where(x => !string.IsNullOrWhiteSpace(x.Content) && x.Content != "0");
    }
}
