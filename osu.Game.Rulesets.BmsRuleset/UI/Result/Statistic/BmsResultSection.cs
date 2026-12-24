using System;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Localisation;

namespace osu.Game.Rulesets.BmsRuleset.UI.Result.Statistic;

internal partial class BmsResultSection(Drawable column) : Container
{
    internal const float CORNER_RADIUS = 6;
    protected readonly Drawable Column = column;

    internal BmsResultSection(Drawable column, Drawable content, float verticalPadding = 4)
        : this(column)
    {
        CreateContent(verticalPadding).Child = content;
    }

    protected Container CreateContent(float verticalPadding)
    {
        RelativeSizeAxes = Axes.Both;
        var content = new Container
        {
            RelativeSizeAxes = Axes.Both,
            Padding = new MarginPadding { Horizontal = 12, Vertical = verticalPadding },
        };
        Children = [CreateBackground(), content];
        return content;
    }

    protected override void Update()
    {
        base.Update();

        // Increasing UI scale leaves fewer layout units in the column. Reduce the gap
        // with it so adjacent cards stay about 6 px apart at 1080p.
        var gap = Math.Min(5, 1 + Column.DrawHeight / 220);
        Padding = new MarginPadding(gap / 2);
    }

    internal static GridContainer CreateHeading(LocalisableString title, Drawable? controls = null) => new()
    {
        RelativeSizeAxes = Axes.X,
        Height = 28,
        ColumnDimensions = [new Dimension(), new Dimension(GridSizeMode.AutoSize)],
        Content = new Drawable?[][] { [new BmsResultFittedText(title, 24), controls] },
    };

    protected static Container CreateBackground() => new()
    {
        RelativeSizeAxes = Axes.Both,
        Masking = true,
        CornerRadius = CORNER_RADIUS,
        BorderThickness = 1,
        BorderColour = Colour4.White.Opacity(0.07f),
        Child = new Box { RelativeSizeAxes = Axes.Both, Colour = BmsResultColours.PANEL, Alpha = 0.6f },
    };
}
