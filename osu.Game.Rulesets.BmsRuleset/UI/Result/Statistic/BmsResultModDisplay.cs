using System;
using osu.Framework.Allocation;
using osu.Framework.Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.Drawables;
using osu.Game.Database;
using osu.Game.Scoring;
using osu.Game.Screens.Play.HUD;
using osuTK;

namespace osu.Game.Rulesets.BmsRuleset.UI.Result.Statistic;

internal partial class BmsResultModDisplay : CompositeDrawable
{
    private readonly ScoreInfo score;
    private readonly StarRatingDisplay? stars;
    private readonly FillFlowContainer flow;
    private readonly BmsResultProfileSelector? selector;

    internal BmsResultModDisplay(ScoreInfo score, bool showStarRating = true, BmsResultProfileSelector? selector = null)
    {
        this.score = score;
        this.selector = selector;
        RelativeSizeAxes = Axes.Both;
        AddInternal(flow = new FillFlowContainer
        {
            Anchor = Anchor.Centre,
            Origin = Anchor.Centre,
            AutoSizeAxes = Axes.Both,
            Direction = FillDirection.Horizontal,
            Spacing = new Vector2(4, 0),
        });
        if (selector != null)
            AddInternal(selector);

        var beatmap = score.BeatmapInfo!;

        if (showStarRating)
        {
            flow.Add(stars = new StarRatingDisplay(new StarDifficulty(beatmap.StarRating, 0))
            {
                Anchor = Anchor.CentreLeft,
                Origin = Anchor.CentreLeft,
            });
        }

        var difficultyIcon = new BmsResultDifficultyIcon(score)
        {
            Anchor = Anchor.CentreLeft,
            Origin = Anchor.CentreLeft,
            ShowTooltip = showStarRating,
        };

        if (stars != null)
            difficultyIcon.Current.BindTo(stars.Current);

        flow.AddRange(
        [
            difficultyIcon,
            new ModDisplay
            {
                Anchor = Anchor.CentreLeft,
                Origin = Anchor.CentreLeft,
                ExpansionMode = ExpansionMode.AlwaysExpanded,
                Current = { Value = score.Mods },
                Scale = new Vector2(0.5f),
            },
        ]);
    }

    protected override void UpdateAfterChildren()
    {
        base.UpdateAfterChildren();

        // Shrink the badges and selector together. Only unusually long mod lists need
        // further compression to keep the selector and its restore button usable.
        const float gap = 8;
        var reserved = 0f;
        if (selector != null)
        {
            var scale = Math.Clamp((DrawWidth - gap) / (flow.DrawWidth + selector.DrawWidth), 0.75f, 1);
            selector.Scale = new Vector2(scale);
            reserved = selector.DrawWidth * scale + gap;
        }

        var width = Math.Clamp(DrawWidth - reserved, 0, flow.DrawWidth);
        flow.Scale = new Vector2(width / Math.Max(1, flow.DrawWidth));
        flow.X = -reserved / 2;
        if (selector != null)
            selector.X = (width + gap) / 2;
    }

    [BackgroundDependencyLoader]
    private void load(RealmAccess realm, BeatmapDifficultyCache difficultyCache)
    {
        // Local beatmaps can use mod-adjusted difficulty; remote scores retain their supplied star rating.
        if (stars != null && realm.Run(database => database.Find<BeatmapInfo>(score.BeatmapInfo!.ID)) != null)
            stars.Current.Value = difficultyCache.GetDifficultyAsync(score.BeatmapInfo!, score.Ruleset, score.Mods).GetResultSafely() ?? stars.Current.Value;
    }
}
