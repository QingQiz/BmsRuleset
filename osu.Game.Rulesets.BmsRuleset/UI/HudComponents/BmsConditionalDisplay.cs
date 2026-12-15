using System;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Animations;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.UserInterface;
using osu.Framework.Utils;
using osu.Game.Configuration;
using osu.Game.Graphics.Sprites;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Configuration;
using osu.Game.Rulesets.BmsRuleset.IO.Input;
using osu.Game.Rulesets.BmsRuleset.Localisation;
using osu.Game.Rulesets.BmsRuleset.UI.Gameplay;
using osu.Game.Rulesets.BmsRuleset.UI.Settings.Components;
using osu.Game.Rulesets.BmsRuleset.UI.Skinning.Configuration;
using osu.Game.Rulesets.BmsRuleset.UI.Skinning.Embedded;
using osu.Game.Rulesets.Scoring;
using osu.Game.Rulesets.UI;
using osu.Game.Skinning;

namespace osu.Game.Rulesets.BmsRuleset.UI.HudComponents;

public sealed partial class BmsConditionalDisplay : BmsHudComponent
{
    public enum JudgementRange
    {
        Exact,
        AtOrBelow,
        AtOrAbove,
    }

    private const int any_lane = -1;
    private const double static_duration_ms = 200;

    /// <summary>Logical <see cref="BmsAction"/> identifier, or -1 for all lanes. The same key can have different column indices across layouts.</summary>
    [SettingSource(typeof(BmsStrings), nameof(BmsStrings.ConditionalLane), SettingControlType = typeof(LaneSelector))]
    public BindableInt Lane { get; } = new(any_lane);

    /// <summary>Profile judgement slot to compare against, or <see cref="HitResult.None"/> for any grade.</summary>
    [SettingSource(typeof(BmsStrings), nameof(BmsStrings.Judgement), SettingControlType = typeof(GradeSelector))]
    public Bindable<HitResult> Grade { get; } = new(HitResult.None);

    /// <summary>Inclusive comparison with the selected grade, ignored when any grade is selected.</summary>
    [SettingSource(typeof(BmsStrings), nameof(BmsStrings.ConditionalRange), SettingControlType = typeof(RangeSelector))]
    public Bindable<JudgementRange> Range { get; } = new(JudgementRange.Exact);

    /// <summary>Required timing direction, or None to accept all judgements including exact and untimed results.</summary>
    [SettingSource(typeof(BmsStrings), nameof(BmsStrings.ConditionalDirection), SettingControlType = typeof(DirectionSelector))]
    public Bindable<BmsTimingDirection> Direction { get; } = new(BmsTimingDirection.None);

    /// <summary>Image or sequence key in the current skin. Empty leaves the component unconfigured.</summary>
    [SettingSource(typeof(BmsStrings), nameof(BmsStrings.ConditionalImage), nameof(BmsStrings.JudgementDisplayImageDescription), SettingControlType = typeof(ImageSelector))]
    public Bindable<string> Image { get; } = new(string.Empty);

    /// <summary>Whether a non-matching judgement on a watched lane immediately ends the current display.</summary>
    [SettingSource(typeof(BmsStrings), nameof(BmsStrings.ConditionalHideOnMismatch), SettingControlType = typeof(BmsSkinFormCheckBox))]
    public BindableBool HideOnMismatch { get; } = new();

    [Resolved]
    private DrawableRuleset drawableRuleset { get; set; } = null!;

    private BmsPlayfield playfield => (BmsPlayfield)drawableRuleset.Playfield;
    private BmsGameplayEvents? gameplayEvents;
    private Drawable? image;

    /// <summary>Zero-based column for this layout, -1 for all lanes or null if the saved lane is absent.</summary>
    private int? watchedColumn;

    /// <summary>Selected comparison grade for this profile, None for any grade or null if unavailable.</summary>
    private HitResult? threshold;

    /// <summary>Song time in milliseconds of the last trigger, or null while idle or previewing.</summary>
    private double? triggeredAt;

    public BmsConditionalDisplay()
    {
        Anchor = Anchor.Centre;
        Origin = Anchor.Centre;
        AutoSizeAxes = Axes.Both;
        Alpha = 0;
    }

    protected override void LoadComplete()
    {
        base.LoadComplete();
        if (drawableRuleset is not BmsDrawableRuleset ruleset)
            return;

        gameplayEvents = ruleset.GameplayEvents;
        gameplayEvents.JudgementDisplayed += onJudgement;
        gameplayEvents.ReplaySeeked += resetDisplay;
        if (SkinEditor != null)
            SkinEditor.State.ValueChanged += onEditorChanged;

        var layout = playfield.LayoutVariant;
        var profile = playfield.EngineChart.Profile;
        Lane.BindValueChanged(change => watchedColumn = change.NewValue == any_lane
            ? any_lane : BmsKeyBindingConfiguration.ActionToColumn((BmsAction)change.NewValue, layout), true);
        Grade.BindValueChanged(change => threshold = change.NewValue == HitResult.None || profile.HasJudgement(change.NewValue)
            ? change.NewValue : null, true);

        // SkinnableContainer reloads its components on a skin change. Stage-only layout edits also invalidate
        // GameplaySkin, but never change the selected file, so they must not restart this display.
        Image.BindValueChanged(_ => loadImage(), true);
    }

    private void loadImage()
    {
        image = string.IsNullOrEmpty(Image.Value) ? null : BmsSkinImageFiles.Parse(Image.Value).CreateDrawable(playfield.GameplaySkin, looping: false);
        if (image != null)
        {
            // HUD components can be outside the gameplay clock. Freeze frame playback and expiry together on pause.
            image.Clock = drawableRuleset.FrameStableClock;
            image.ProcessCustomClock = false;
        }

        InternalChild = image ?? new OsuSpriteText { Text = BmsStrings.ConditionalDisplay };
        resetDisplay();
    }

    private bool editing => SkinEditor?.State.Value == Visibility.Visible;

    private void onEditorChanged(ValueChangedEvent<Visibility> _) => resetDisplay();

    private void resetDisplay()
    {
        triggeredAt = null;
        Alpha = editing ? 1 : 0;
        (image as IFramedAnimation)?.GotoAndStop(0);
    }

    private void onJudgement(BmsDisplayedJudgement judgement)
    {
        if (image == null || editing)
            return;

        // Ignore other lanes before applying the hide rule, even for simultaneous chords.
        if (watchedColumn != any_lane && watchedColumn != judgement.Column)
            return;

        if ((Direction.Value != BmsTimingDirection.None && Direction.Value != judgement.Direction) || !matchesGrade(judgement.Result))
        {
            if (HideOnMismatch.Value && triggeredAt.HasValue)
                resetDisplay();
            return;
        }

        triggeredAt = drawableRuleset.FrameStableClock.CurrentTime;
        Alpha = 1;
        (image as IFramedAnimation)?.GotoAndPlay(0);
    }

    private bool matchesGrade(HitResult result)
    {
        if (threshold is not { } grade)
            return false;
        if (grade == HitResult.None)
            return true;

        return Range.Value switch
        {
            JudgementRange.AtOrBelow => result <= grade,
            JudgementRange.AtOrAbove => result >= grade,
            _ => result == grade,
        };
    }

    protected override void Update()
    {
        base.Update();
        if (triggeredAt is not { } start)
            return;

        var elapsed = drawableRuleset.FrameStableClock.CurrentTime - start;
        // Animation.Duration sums fractional frame lengths (six 60 Hz frames can exceed 100 ms by an ulp).
        if (elapsed < 0 || Precision.AlmostBigger(elapsed, (image as IAnimation)?.Duration ?? static_duration_ms))
            resetDisplay();
    }

    protected override void Dispose(bool isDisposing)
    {
        if (gameplayEvents != null)
        {
            gameplayEvents.JudgementDisplayed -= onJudgement;
            gameplayEvents.ReplaySeeked -= resetDisplay;
            if (SkinEditor != null)
                SkinEditor.State.ValueChanged -= onEditorChanged;
        }

        base.Dispose(isDisposing);
    }

    private sealed partial class LaneSelector : BmsSkinFormSetting<int>
    {
        protected override IHasCurrentValue<int> CreateFormControl()
        {
            var field = ((BmsConditionalDisplay)SettingSourceObject).playfield;
            var layout = field.LayoutVariant;
            var lanes = Enumerable.Range(0, field.TotalColumns)
                                  .Select(i => BmsStageColumnLayout.ColumnAtVisualIndex(layout, i, field.TotalColumns))
                                  .Select(column => BmsKeyBindingConfiguration.ActionForColumn(layout, column))
                                  .OfType<BmsAction>().Select(action => (int)action);
            return new BmsSkinEditorControls.Dropdown<int>(lane => lane == any_lane ? BmsStrings.ConditionalAnyLane : ((BmsAction)lane).GetLocalisableDescription())
            {
                Caption = LabelText,
                Items = lanes.Prepend(any_lane).Append(Current.Value).Distinct(),
            };
        }
    }

    private sealed partial class GradeSelector : BmsSkinFormSetting<HitResult>
    {
        protected override IHasCurrentValue<HitResult> CreateFormControl()
        {
            var profile = ((BmsConditionalDisplay)SettingSourceObject).playfield.EngineChart.Profile;
            return new BmsSkinEditorControls.Dropdown<HitResult>(grade => grade == HitResult.None ? BmsStrings.ConditionalAnyGrade : profile.JudgementLabel(grade))
            {
                Caption = LabelText,
                Items = BmsRuleset.STATIC_VALID_HIT_RESULTS.Where(profile.HasJudgement).Prepend(HitResult.None).Append(Current.Value).Distinct(),
            };
        }
    }

    private sealed partial class RangeSelector : BmsSkinFormSetting<JudgementRange>
    {
        private readonly Bindable<HitResult> grade = new();

        protected override IHasCurrentValue<JudgementRange> CreateFormControl()
        {
            grade.BindTo(((BmsConditionalDisplay)SettingSourceObject).Grade);
            grade.BindValueChanged(change => Alpha = change.NewValue == HitResult.None ? 0 : 1, true);
            return new BmsSkinEditorControls.Dropdown<JudgementRange>(range => range switch
            {
                JudgementRange.AtOrBelow => BmsStrings.ConditionalAtOrBelow,
                JudgementRange.AtOrAbove => BmsStrings.ConditionalAtOrAbove,
                _ => BmsStrings.ConditionalExact,
            })
            {
                Caption = LabelText,
                Items = Enum.GetValues<JudgementRange>(),
            };
        }
    }

    private sealed partial class DirectionSelector : BmsSkinFormSetting<BmsTimingDirection>
    {
        protected override IHasCurrentValue<BmsTimingDirection> CreateFormControl() => new BmsSkinEditorControls.Dropdown<BmsTimingDirection>(direction => direction switch
        {
            BmsTimingDirection.Fast => BmsStrings.Fast,
            BmsTimingDirection.Slow => BmsStrings.Slow,
            _ => BmsStrings.ConditionalAnyDirection,
        })
        {
            Caption = LabelText,
            Items = Enum.GetValues<BmsTimingDirection>(),
        };
    }

    private sealed partial class ImageSelector : BmsSkinFormSetting<string>
    {
        protected override IHasCurrentValue<string> CreateFormControl()
        {
            var field = ((BmsConditionalDisplay)SettingSourceObject).playfield;
            var files = BmsSkinImageFiles.AnimationChoices(Dependencies.Get<SkinManager>(), field.GameplaySkin);
            var control = BmsSkinEditorControls.CreateImageDropdown(files, Current.Value, LabelText, BmsStrings.ConditionalNoImage);
            control.HintText = TooltipText;
            return control;
        }
    }
}
