using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;

namespace osu.Game.Rulesets.BmsRuleset.UI.Result;

internal partial class BmsResultColumns : GridContainer
{
    internal BmsResultColumns(Drawable? overview = null, Drawable? charts = null)
    {
        RelativeSizeAxes = Axes.Both;
        Padding = new MarginPadding { Horizontal = 8, Vertical = 6 };
        ColumnDimensions = [new Dimension(GridSizeMode.Relative, 0.215f, minSize: 222, maxSize: 360), new Dimension()];
        Content = new[]
        {
            new[]
            {
                overview ?? new Container(),
                charts ?? new Container(),
            },
        };
    }
}
