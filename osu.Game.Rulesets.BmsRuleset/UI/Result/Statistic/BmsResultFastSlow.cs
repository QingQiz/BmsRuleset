using System.Collections.Generic;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement.Profiles;
using osu.Game.Rulesets.BmsRuleset.Localisation;
using osu.Game.Rulesets.Scoring;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Rulesets.BmsRuleset.UI.Result.Statistic;

internal partial class BmsResultFastSlow : CompositeDrawable
{
    internal int FastCount { get; }

    internal int SlowCount { get; }

    internal double FastProportion { get; }

    internal static (int Fast, int Slow) Count(GameplayProfile profile, IReadOnlyList<HitEvent> hitEvents)
    {
        var fast = 0;
        var slow = 0;

        foreach (var hit in hitEvents)
        {
            if (!profile.IsTimingEvent(hit) || !profile.CountsForFastSlow(hit.Result))
                continue;

            if (hit.TimeOffset < 0)
                fast++;
            else if (hit.TimeOffset > 0)
                slow++;
        }

        return (fast, slow);
    }

    internal BmsResultFastSlow((int Fast, int Slow) timing)
    {
        RelativeSizeAxes = Axes.Both;
        (FastCount, SlowCount) = timing;
        var total = FastCount + SlowCount;
        FastProportion = total > 0 ? (double)FastCount / total : 0;

        var track = new Container
        {
            RelativeSizeAxes = Axes.Both,
            Children =
            [
                new CircularContainer
                {
                    Name = "Fast slow balance bar",
                    RelativeSizeAxes = Axes.Both,
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    Height = 0.6f,
                    Masking = true,
                    Children =
                    [
                        new Box { RelativeSizeAxes = Axes.Both, Colour = OsuColour.Gray(0.4f), Alpha = 0.35f },
                        new Box
                        {
                            RelativeSizeAxes = Axes.Both,
                            Width = (float)FastProportion,
                            Colour = BmsResultColours.FAST,
                        },
                        new Box
                        {
                            RelativeSizeAxes = Axes.Both,
                            Anchor = Anchor.TopRight,
                            Origin = Anchor.TopRight,
                            Width = total > 0 ? 1 - (float)FastProportion : 0,
                            Colour = BmsResultColours.SLOW,
                        },
                    ],
                },
                new Box
                {
                    Name = "Fast slow midpoint",
                    RelativeSizeAxes = Axes.Y,
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    Width = 1.5f,
                    Height = 0.9f,
                    Colour = Color4.White,
                },
            ],
        };
        var counts = new GridContainer
        {
            RelativeSizeAxes = Axes.Both,
            Content = new Drawable[][] { [timingCount(FastCount, true), timingCount(SlowCount, false)] },
        };
        InternalChild = new GridContainer
        {
            RelativeSizeAxes = Axes.Both,
            RowDimensions = [new Dimension(), new Dimension(GridSizeMode.Relative, 0.35f)],
            Content = new Drawable[][] { [counts], [track] },
        };
    }

    private static BmsResultFittedContainer timingCount(int count, bool fast)
    {
        var anchor = fast ? Anchor.CentreLeft : Anchor.CentreRight;
        var label = new OsuSpriteText
        {
            Anchor = Anchor.CentreLeft,
            Origin = Anchor.CentreLeft,
            Text = fast ? BmsStrings.Fast : BmsStrings.Slow,
            Colour = fast ? BmsResultColours.FAST : BmsResultColours.SLOW,
            Font = OsuFont.GetFont(size: 21, weight: FontWeight.Bold),
        };
        var number = new OsuSpriteText
        {
            Anchor = Anchor.CentreLeft,
            Origin = Anchor.CentreLeft,
            Text = BmsStrings.ResultNumber(count),
            Font = OsuFont.GetFont(size: 25, weight: FontWeight.Bold),
        };
        return new BmsResultFittedContainer(new FillFlowContainer
        {
            Anchor = anchor,
            Origin = anchor,
            AutoSizeAxes = Axes.Both,
            Direction = FillDirection.Horizontal,
            Spacing = new Vector2(8, 0),
            Children = fast ? [label, number] : [number, label],
        });
    }
}
