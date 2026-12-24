using System.Linq;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Cursor;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Course;
using osu.Game.Rulesets.BmsRuleset.UI.Result.Statistic;
using osu.Game.Scoring;

namespace osu.Game.Rulesets.BmsRuleset.UI.Result.Course;

internal partial class BmsCourseResultsLayout : CompositeDrawable
{
    internal BmsCourseAggregateStatistics AggregateStatistics { get; }

    internal BmsResultOverview Overview { get; }

    private readonly ScoreInfo aggregate;
    private (int Fast, int Slow)? aggregateTiming;

    internal BmsCourseResultsLayout(BmsCourseSession session, ScoreInfo aggregate, Bindable<int?> selectedStage)
    {
        this.aggregate = aggregate;
        RelativeSizeAxes = Axes.Both;
        InternalChildren =
        [
            new BmsResultColumns(Overview = new BmsResultOverview(aggregate, () => new BmsCourseOverviewHeader(session, aggregate, selectedStage),
                plays: session.Stages.Select(stage => stage.Score).OfType<ScoreInfo>())),
            new PopoverContainer
            {
                RelativeSizeAxes = Axes.Both,
                Child = AggregateStatistics = new BmsCourseAggregateStatistics(session, aggregate)
                {
                    RelativeSizeAxes = Axes.Both,
                },
            },
        ];
        AggregateStatistics.TimingLoaded = timing =>
        {
            aggregateTiming = timing;
            if (ReferenceEquals(Overview.Score, aggregate))
                Overview.SetTiming(timing);
        };
    }

    internal void ShowSummary() => Overview.SetScore(aggregate, aggregateTiming);
}
