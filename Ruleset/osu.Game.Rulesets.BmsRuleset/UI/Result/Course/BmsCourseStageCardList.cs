using System;
using System.Linq;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Game.Graphics.Containers;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Course;

namespace osu.Game.Rulesets.BmsRuleset.UI.Result.Course;

internal partial class BmsCourseStageCardList : OsuScrollContainer
{
    private readonly GridContainer cards;

    internal BmsCourseStageCardList(BmsCourseSession session, Bindable<int?> selectedStage)
    {
        RelativeSizeAxes = Axes.Both;
        Padding = new MarginPadding { Top = 4 };
        ScrollbarOverlapsContent = false;
        Child = cards = new GridContainer
        {
            RelativeSizeAxes = Axes.X,
            Content = session.Stages.Select((stage, index) => new Drawable[]
            {
                new Container
                {
                    RelativeSizeAxes = Axes.Both,
                    Padding = new MarginPadding { Vertical = 3 },
                    Child = new BmsCourseStageCard(stage, index, selectedStage),
                },
            }).ToArray(),
        };
    }

    protected override void Update()
    {
        base.Update();

        // Preserve space for the three metadata lines when the course no longer fits in the header.
        cards.Height = Math.Max(DisplayableContent, cards.Content.Count * 38);
    }
}
