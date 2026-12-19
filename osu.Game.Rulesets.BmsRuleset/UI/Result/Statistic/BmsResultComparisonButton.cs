using osu.Framework.Extensions;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Cursor;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Graphics.UserInterface;
using osu.Game.Graphics.UserInterface;
using osu.Game.Rulesets.BmsRuleset.Localisation;
using osu.Game.Scoring;
using osuTK;

namespace osu.Game.Rulesets.BmsRuleset.UI.Result.Statistic;

internal partial class BmsResultComparisonButton : IconButton, IHasPopover
{
    private readonly ScoreInfo score;

    internal BmsResultComparisonButton(ScoreInfo score)
    {
        this.score = score;
        Name = "Result historical best comparison";
        Anchor = Origin = Anchor.CentreRight;
        Size = new Vector2(26);
        Icon = FontAwesome.Solid.ExchangeAlt;
        IconScale = new Vector2(0.7f);
        IconColour = BmsResultColours.ACCENT;
        Content.CornerRadius = 7;
        Add(new Box { RelativeSizeAxes = Axes.Both, Colour = BmsResultColours.ACCENT.Opacity(0.14f), Depth = 1 });
        TooltipText = BmsStrings.ResultCompareBest;
        Action = this.ShowPopover;
    }

    public Popover GetPopover() => new BmsResultComparisonPopover(score);
}
