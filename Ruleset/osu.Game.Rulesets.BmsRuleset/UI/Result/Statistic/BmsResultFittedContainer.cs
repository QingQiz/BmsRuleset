using System;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osuTK;

namespace osu.Game.Rulesets.BmsRuleset.UI.Result.Statistic;

internal partial class BmsResultFittedContainer : CompositeDrawable
{
    private readonly Drawable content;

    /// <summary>Width occupied by the fitted content in the parent layout, excluding unused cell space.</summary>
    internal float FittedWidth => content.DrawWidth * content.Scale.X;

    internal BmsResultFittedContainer(Drawable content)
    {
        this.content = content;
        RelativeSizeAxes = Axes.Both;
        InternalChild = content;
    }

    protected override void UpdateAfterChildren()
    {
        base.UpdateAfterChildren();

        // Scale the entire group to preserve font hierarchy and icon proportions in compact cells.
        var widthScale = ChildSize.X / Math.Max(1, content.DrawWidth);
        var heightScale = ChildSize.Y / Math.Max(1, content.DrawHeight);
        content.Scale = new Vector2(Math.Min(1, Math.Min(widthScale, heightScale)));
    }
}
