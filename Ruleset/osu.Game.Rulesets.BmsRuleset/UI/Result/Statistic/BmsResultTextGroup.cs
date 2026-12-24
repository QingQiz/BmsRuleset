using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osu.Game.Rulesets.BmsRuleset.Localisation;
using osuTK;

namespace osu.Game.Rulesets.BmsRuleset.UI.Result.Statistic;

internal partial class BmsResultTextGroup : BmsResultFittedContainer
{
    internal BmsResultTextGroup(double? value, double? maximum, float size, Anchor anchor)
        : base(createRow(value, maximum, size, anchor))
    {
    }

    private static FillFlowContainer createRow(double? value, double? maximum, float size, Anchor anchor)
    {
        var row = new FillFlowContainer
        {
            Anchor = anchor,
            Origin = anchor,
            AutoSizeAxes = Axes.Both,
            Direction = FillDirection.Horizontal,
            Spacing = new Vector2(4, 0),
        };
        row.Add(new OsuSpriteText
        {
            Anchor = Anchor.BottomLeft,
            Origin = Anchor.BottomLeft,
            Text = BmsStrings.ResultNumber(value),
            Font = OsuFont.GetFont(size: size, weight: FontWeight.Bold),
            UseFullGlyphHeight = false,
        });
        if (maximum > 0)
        {
            row.Add(new OsuSpriteText
            {
                Anchor = Anchor.BottomLeft,
                Origin = Anchor.BottomLeft,
                Text = BmsStrings.ResultMaximum(maximum.Value),
                Font = OsuFont.GetFont(size: size * 0.5f, weight: FontWeight.SemiBold),
                Colour = BmsResultColours.SECONDARY,
                UseFullGlyphHeight = false,
            });
        }

        return row;
    }
}
