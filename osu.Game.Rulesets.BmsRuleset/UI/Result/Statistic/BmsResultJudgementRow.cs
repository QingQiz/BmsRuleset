using System;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Game.Rulesets.BmsRuleset.Localisation;
using osu.Game.Rulesets.Scoring;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement.Profiles;

namespace osu.Game.Rulesets.BmsRuleset.UI.Result.Statistic;

internal partial class BmsResultJudgementRow : CompositeDrawable
{
    private const float bar_height = 0.45f;

    private readonly BmsResultFittedText label;
    private readonly BmsResultFittedText value;
    private readonly Container track;

    internal BmsResultJudgementRow(GameplayProfile profile, HitResult result, int count, int total)
    {
        RelativeSizeAxes = Axes.Both;
        InternalChildren =
        [
            // These limits protect the track from long labels and counts. Only the fitted text reserves space.
            label = new BmsResultFittedText(profile.JudgementLabel(result), 24, colour: profile.JudgementLabelColour(result)) { Width = 0.34f },
            track = new Container
            {
                RelativeSizeAxes = Axes.Both,
                Child = new BmsResultBar(total > 0 ? (double)count / total : 0, profile.JudgementColour(result))
                {
                    Anchor = Anchor.CentreLeft,
                    Origin = Anchor.CentreLeft,
                    Height = bar_height,
                },
            },
            value = new BmsResultFittedText(BmsStrings.ResultNumber(count), 26, Anchor.CentreRight)
            {
                Anchor = Anchor.CentreRight,
                Origin = Anchor.CentreRight,
                Width = 0.24f,
            },
        ];
    }

    internal static void AlignBars(BmsResultJudgementRow[] rows)
    {
        var padding = new MarginPadding();
        foreach (var row in rows)
        {
            var gap = Math.Min(12, row.DrawHeight * bar_height);
            padding.Left = Math.Max(padding.Left, row.label.FittedWidth + gap);
            padding.Right = Math.Max(padding.Right, row.value.FittedWidth + gap);
        }

        foreach (var row in rows)
            row.track.Padding = padding;
    }
}
