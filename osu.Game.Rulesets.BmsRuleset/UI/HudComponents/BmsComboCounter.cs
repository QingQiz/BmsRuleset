using System.Globalization;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Threading;
using osu.Game.Configuration;
using osu.Game.Rulesets.BmsRuleset.Localisation;
using osu.Game.Rulesets.BmsRuleset.UI.Gameplay;
using osu.Game.Rulesets.BmsRuleset.UI.Settings.Components;
using osu.Game.Rulesets.BmsRuleset.UI.Skinning.Configuration;
using osu.Game.Rulesets.Scoring;
using osu.Game.Rulesets.UI;
using osu.Game.Skinning;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Rulesets.BmsRuleset.UI.HudComponents;

public sealed partial class BmsComboCounter : BmsHudComponent
{

    [SettingSource(typeof(BmsStrings), nameof(BmsStrings.AutoHideDelay), nameof(BmsStrings.AutoHideDelayDescription),
        SettingControlType = typeof(BmsSkinFormSlider<float>))]
    public BindableFloat AutoHideDelay { get; } = new(3f)
    {
        MinValue = -1f,
        MaxValue = 100f,
        Precision = 1f,
    };

    [SettingSource(typeof(BmsStrings), nameof(BmsStrings.MinVisibleCombo), nameof(BmsStrings.MinVisibleComboDescription),
        SettingControlType = typeof(BmsSkinFormSlider<int>))]
    public Bindable<int> MinVisibleCombo { get; } = new BindableInt(10)
    {
        MinValue = 0,
        MaxValue = 100,
    };

    public Bindable<int> Current { get; } = new BindableInt { MinValue = 0 };

    public int DisplayedCount
    {
        get;
        private set
        {
            if (field.Equals(value))
                return;

            displayedCountText.Text = value.ToString(CultureInfo.InvariantCulture);
            counterContainer.Size = displayedCountText.Size;
            field = value;
        }
    }

    private const double fade_out_duration = 100;
    private const double rolling_duration = 20;

    private bool countUpdatePending;
    private bool countIncrementPending;
    private int? pendingBrokenCombo;

    private bool autoHidden;
    private ScheduledDelegate? autoHideTask;

    private Container counterContainer = null!;
    private LegacySpriteText popOutCountText = null!;
    private LegacySpriteText displayedCountText = null!;

    private Color4 breakColour = Color4.Red;
    private IBmsGameplayEvents? gameplayEvents;

    [Resolved]
    private ISkinSource skin { get; set; } = null!;

    public BmsComboCounter()
    {
        Anchor = Anchor.TopCentre;
        Origin = Anchor.Centre;
        AlwaysPresent = true;
        AutoSizeAxes = Axes.Both;
    }

    internal void ApplyDefaultPosition()
    {
        Y = skin.GetConfig<BmsSkinConfigurationLookup, float>(
            new BmsSkinConfigurationLookup(LegacyManiaSkinConfigurationLookups.ComboPosition)
        )?.Value ?? 300;
    }

    protected override void Dispose(bool isDisposing)
    {
        if (gameplayEvents != null) gameplayEvents.ReplaySeeked -= resetReplayDisplay;
        base.Dispose(isDisposing);
    }

    private void resetReplayDisplay()
    {
        countUpdatePending = countIncrementPending = false;
        pendingBrokenCombo = null;
        autoHideTask?.Cancel();
        ClearTransforms();
        displayedCountText.ClearTransforms();
        popOutCountText.ClearTransforms();
        displayedCountText.Scale = Vector2.One;
        displayedCountText.Colour = Color4.White;
        displayedCountText.Alpha = Current.Value >= MinVisibleCombo.Value ? 1 : 0;
        popOutCountText.Hide();
        DisplayedCount = Current.Value;
        scheduleAutoHide();
    }

    protected override void LoadComplete()
    {
        base.LoadComplete();

        displayedCountText.Text = Current.Value.ToString(CultureInfo.InvariantCulture);
        popOutCountText.Text = Current.Value.ToString(CultureInfo.InvariantCulture);

        Current.BindValueChanged(combo =>
        {
            countUpdatePending = true;
            countIncrementPending = combo.NewValue == combo.OldValue + 1;
            if (combo.NewValue == 0 && combo.OldValue > 0)
                pendingBrokenCombo = combo.OldValue;
        }, true);

        counterContainer.Size = displayedCountText.Size;
    }

    [BackgroundDependencyLoader(true)]
    private void load(ScoreProcessor scoreProcessor, DrawableRuleset? drawableRuleset)
    {
        gameplayEvents = (drawableRuleset as BmsDrawableRuleset)?.GameplayEvents;
        if (gameplayEvents != null) gameplayEvents.ReplaySeeked += resetReplayDisplay;

        breakColour = skin.GetConfig<BmsSkinConfigurationLookup, Color4>(
            new BmsSkinConfigurationLookup(LegacyManiaSkinConfigurationLookups.ComboBreakColour)
        )?.Value ?? Color4.Red;

        InternalChildren =
        [
            counterContainer = new Container
            {
                AlwaysPresent = true,
                Children =
                [
                    popOutCountText = new LegacySpriteText(LegacyFont.Combo)
                    {
                        Alpha = 0,
                        Blending = BlendingParameters.Additive,
                        BypassAutoSizeAxes = Axes.Both,
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                    },
                    displayedCountText = new LegacySpriteText(LegacyFont.Combo)
                    {
                        Alpha = 0,
                        AlwaysPresent = true,
                        BypassAutoSizeAxes = Axes.Both,
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                    },
                ],
            },
        ];

        Current.BindTo(scoreProcessor.Combo);
    }

    private void updateCount(bool rolling)
    {
        if (!IsLoaded)
            return;

        if (!rolling)
        {
            FinishTransforms(false, nameof(DisplayedCount));

            if (countIncrementPending)
                onCountIncrement();
            else
                onCountChange();
        }
        else
            onCountRolling();

        scheduleAutoHide();
    }

    protected override void Update()
    {
        base.Update();
        if (!countUpdatePending)
            return;

        // Thousands of replay judgements may land before the next HUD frame. Building glyphs
        // and scheduling pop/auto-hide transforms for intermediate counts cannot be seen.
        countUpdatePending = false;
        if (pendingBrokenCombo is { } brokenCombo)
        {
            // A break's red flash survives later hits in the same frame. The final transition
            // also distinguishes a real +1 from a restored count after seeking.
            if (Current.Value == 0)
                DisplayedCount = brokenCombo;
            else
                displayedCountText.FlashColour(breakColour, 2000, Easing.OutQuint);
            pendingBrokenCombo = null;
        }
        updateCount(Current.Value == 0);
    }

    private void scheduleAutoHide()
    {
        autoHideTask?.Cancel();

        // Don't interfere with combo-break animation.
        if (Current.Value == 0)
            return;

        // AutoHideDelay = -1 means never auto-hide.
        if (AutoHideDelay.Value < 0)
            return;

        var threshold = MinVisibleCombo.Value;

        if (Current.Value < threshold)
        {
            if (!autoHidden)
            {
                autoHidden = true;
                this.FadeOut(200);
            }
        }
        else
        {
            if (autoHidden)
            {
                autoHidden = false;
                this.FadeIn(200);
            }

            autoHideTask = Scheduler.AddDelayed(() =>
            {
                if (Current.Value == 0)
                    return;

                autoHidden = true;
                this.FadeOut(200);
            }, AutoHideDelay.Value * 1000);
        }
    }

    private void onCountIncrement()
    {
        popOutCountText.Hide();

        DisplayedCount = Current.Value;
        displayedCountText.ScaleTo(new Vector2(1f, 1.4f))
            .ScaleTo(new Vector2(1f), 300, Easing.Out);

        if (Current.Value >= MinVisibleCombo.Value)
            displayedCountText.FadeIn(120);
    }

    private void onCountChange()
    {
        popOutCountText.Hide();

        if (Current.Value == 0)
        {
            displayedCountText.FadeOut();
            displayedCountText.FlashColour(breakColour, 2000, Easing.OutQuint);
        }

        DisplayedCount = Current.Value;

        if (Current.Value >= MinVisibleCombo.Value)
            displayedCountText.FadeIn(120);

        displayedCountText.ScaleTo(1f);
    }

    private void onCountRolling()
    {
        if (DisplayedCount > 0)
        {
            popOutCountText.Text = DisplayedCount.ToString(CultureInfo.InvariantCulture);
            popOutCountText.FadeTo(0.8f).FadeOut(200)
                .ScaleTo(1f).ScaleTo(4f, 200);

            displayedCountText.FadeTo(0.5f, 300);

            if (Current.Value == 0)
                displayedCountText.FlashColour(breakColour, 2000, Easing.OutQuint);
        }

        if (DisplayedCount == 0 && Current.Value == 0)
            displayedCountText.FadeOut(fade_out_duration);

        this.TransformTo(nameof(DisplayedCount), Current.Value, getProportionalDuration(DisplayedCount, Current.Value));
    }

    private double getProportionalDuration(int currentValue, int newValue)
    {
        double difference = currentValue > newValue ? currentValue - newValue : newValue - currentValue;
        return difference * rolling_duration;
    }
}
