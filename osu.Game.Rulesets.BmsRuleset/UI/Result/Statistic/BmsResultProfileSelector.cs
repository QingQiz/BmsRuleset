using System;
using System.Linq;
using osu.Framework.Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Cursor;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Graphics.UserInterface;
using osu.Framework.Localisation;
using osu.Game.Beatmaps;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterface;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Mods.Profiles;
using osu.Game.Rulesets.BmsRuleset.Localisation;
using osu.Game.Scoring;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Rulesets.BmsRuleset.UI.Result.Statistic;

internal partial class BmsResultProfileSelector : OsuAnimatedButton, IHasPopover
{
    private readonly IBeatmapInfo beatmapInfo;
    private readonly IGameplayProfileMod? original;
    private readonly IGameplayProfileMod? current;
    private readonly OsuSpriteText label;
    private readonly LocalisableString caption;

    internal Action<BmsResultProfileSelector, IGameplayProfileMod?>? Selected { get; set; }

    internal bool IsSimulation => !IsOriginal(current);

    internal bool IsOriginal(IGameplayProfileMod? profile) => profile?.GetType() == original?.GetType();

    internal BmsResultProfileSelector(ScoreInfo source, ScoreInfo displayed)
    {
        beatmapInfo = displayed.BeatmapInfo!;
        original = source.Mods.OfType<IGameplayProfileMod>().FirstOrDefault();
        current = displayed.Mods.OfType<IGameplayProfileMod>().FirstOrDefault();
        var name = current?.Name ?? BmsStrings.ResultProfileBms;
        caption = IsSimulation ? BmsStrings.ResultSimulatedProfile(name) : name;
        var ink = IsSimulation ? new Color4(25, 34, 43, 255) : BmsResultColours.ACCENT;
        Anchor = Origin = Anchor.Centre;
        AutoSizeAxes = Axes.X;
        Height = 24;
        Content.CornerRadius = 7;
        ScaleOnMouseDown = 0.96f;
        Action = this.ShowPopover;
        var row = new FillFlowContainer
        {
            AutoSizeAxes = Axes.X,
            RelativeSizeAxes = Axes.Y,
            Direction = FillDirection.Horizontal,
            Spacing = new Vector2(5, 0),
            Padding = new MarginPadding { Left = 8, Right = IsSimulation ? 0 : 8 },
        };
        if (!IsSimulation)
            row.Add(icon(FontAwesome.Solid.SlidersH, 14));
        row.Add(label = new OsuSpriteText
        {
            Anchor = Anchor.CentreLeft,
            Origin = Anchor.CentreLeft,
            Font = OsuFont.GetFont(size: IsSimulation ? 15 : 16, weight: FontWeight.Bold),
            Colour = ink,
            Text = caption,
        });
        row.Add(icon(FontAwesome.Solid.ChevronDown, 10));
        if (IsSimulation)
        {
            var restore = new IconButton
            {
                Anchor = Anchor.CentreLeft,
                Origin = Anchor.CentreLeft,
                Icon = FontAwesome.Solid.Times,
                IconScale = new Vector2(0.6f),
                Size = new Vector2(24),
                IconColour = ink,
                IconHoverColour = Colour4.White,
                TooltipText = BmsStrings.ResultRestore,
                Action = () => Selected?.Invoke(this, original),
            };
            restore.Add(new Box
            {
                Anchor = Anchor.CentreLeft,
                Origin = Anchor.CentreLeft,
                Size = new Vector2(1, 14),
                Colour = ink,
                Alpha = 0.25f,
            });
            row.Add(restore);
        }

        AddRange(
        [
            new Box { RelativeSizeAxes = Axes.Both, Colour = BmsResultColours.ACCENT, Alpha = IsSimulation ? 1 : 0.16f, Depth = 1 },
            row,
        ]);
        Enabled.Value = IsSimulation;
        TooltipText = IsSimulation ? BmsStrings.ResultSimulate : BmsStrings.ResultSimulationRequiresReplay;

        SpriteIcon icon(IconUsage glyph, float size) => new()
        {
            Anchor = Anchor.CentreLeft,
            Origin = Anchor.CentreLeft,
            Icon = glyph,
            Size = new Vector2(size),
            Colour = ink,
        };
    }

    internal void SetReady(bool failed = false)
    {
        Enabled.Value = true;
        label.Text = caption;
        TooltipText = failed ? BmsStrings.ResultSimulationFailed : BmsStrings.ResultSimulate;
    }

    public Popover GetPopover()
    {
        var list = new FillFlowContainer
        {
            Width = 340,
            AutoSizeAxes = Axes.Y,
            Direction = FillDirection.Vertical,
            Spacing = new Vector2(0, 4),
            Padding = new MarginPadding(10),
        };
        list.Add(new OsuSpriteText
        {
            Text = BmsStrings.ResultSimulate,
            Font = OsuFont.GetFont(size: 19, weight: FontWeight.Bold),
            Margin = new MarginPadding { Horizontal = 8, Vertical = 6 },
        });
        addOption(original);
        if (original != null)
            addOption(null);
        foreach (var mod in new BmsRuleset().AllMods.OfType<IGameplayProfileMod>().Where(mod => !IsOriginal(mod)))
            addOption(mod);

        return new ProfilePopover { Child = list };

        void addOption(IGameplayProfileMod? target)
        {
            var active = target?.GetType() == current?.GetType();
            var profile = active ? current : target;
            var detail = IsOriginal(target) ? BmsStrings.ResultOriginal : profile?.GetProfileSummary(beatmapInfo) ?? default;
            list.Add(new ProfileOption(profile?.Name ?? BmsStrings.ResultProfileBms, detail, active)
            {
                Action = () =>
                {
                    this.HidePopover();
                    if (active)
                        return;

                    Enabled.Value = false;
                    label.Text = BmsStrings.ResultSimulating;
                    TooltipText = BmsStrings.ResultSimulating;
                    Selected?.Invoke(this, target);
                },
            });
        }
    }

    private partial class ProfilePopover : OsuPopover
    {
        internal ProfilePopover()
            : base(false)
        {
            AllowableAnchors = [Anchor.CentreRight, Anchor.BottomCentre, Anchor.TopCentre];
            Body.Margin = new MarginPadding(18);
            Body.CornerRadius = 12;
            Body.BorderThickness = 1;
            Body.BorderColour = Colour4.White.Opacity(0.08f);
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();
            Background.Colour = new Colour4(26, 30, 36, 255);
        }
    }

    private partial class ProfileOption : OsuAnimatedButton
    {
        internal ProfileOption(LocalisableString name, LocalisableString detail, bool active)
        {
            RelativeSizeAxes = Axes.X;
            Height = 42;
            Content.CornerRadius = 7;
            ScaleOnMouseDown = 0.98f;
            AddRange(
            [
                new Box { RelativeSizeAxes = Axes.Both, Colour = BmsResultColours.ACCENT, Alpha = active ? 0.16f : 0 },
                new SpriteIcon
                {
                    Anchor = Anchor.CentreLeft, Origin = Anchor.CentreLeft, X = 9, Size = new Vector2(14),
                    Icon = FontAwesome.Solid.Check, Colour = BmsResultColours.ACCENT, Alpha = active ? 1 : 0,
                },
                new GridContainer
                {
                    RelativeSizeAxes = Axes.Both,
                    Padding = new MarginPadding { Left = 32, Right = 10 },
                    ColumnDimensions = [new Dimension(GridSizeMode.Absolute, 103), new Dimension()],
                    Content = new Drawable[][]
                    {
                        [
                            new BmsResultFittedText(name, 18, colour: active ? BmsResultColours.ACCENT : Color4.White),
                            new BmsResultFittedText(detail, 15, Anchor.CentreRight, Colour4.White.Opacity(0.75f)),
                        ],
                    },
                },
            ]);
        }
    }
}
