using System.Numerics;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.UserInterface;
using osu.Framework.Localisation;
using osu.Game.Graphics;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Overlays.Settings;

namespace osu.Game.Rulesets.BmsRuleset.UI.Settings.Components;

// The skin toolbox requires a SettingsItem for SettingSource and listens to its SettingChanged event for undo.
internal abstract partial class BmsSkinFormSetting<T> : SettingsItem<T>
{
    protected BmsSkinFormSetting()
    {
        ShowsDefaultIndicator = false;
        Padding = default;
    }

    public override LocalisableString LabelText { get; set; }

    protected sealed override Drawable CreateControl() => new FormHost();

    protected abstract IHasCurrentValue<T> CreateFormControl();

    [BackgroundDependencyLoader]
    private void load(OsuColour colours)
    {
        // The setting source fills in the caption, hint and bindable after SettingsItem constructs its control.
        var form = CreateFormControl();
        form.Current = Current;
        ((FormHost)Control).Child = form.WithCaptionActions(colours);
    }

    protected override void LoadComplete()
    {
        base.LoadComplete();

        // The reset button is in the caption, so the settings gutter isn't needed.
        ((Container)FlowContent.Parent!).Padding = default;
    }

    private sealed partial class FormHost : Container, IHasCurrentValue<T>
    {
        private readonly IBindableWithCurrent<T> current = IBindableWithCurrent<T>.Create();

        public FormHost()
        {
            RelativeSizeAxes = Axes.X;
            AutoSizeAxes = Axes.Y;
        }

        public Bindable<T> Current
        {
            get => current.Current;
            set => current.Current = value;
        }
    }
}

internal sealed partial class BmsSkinFormCheckBox : BmsSkinFormSetting<bool>
{
    protected override IHasCurrentValue<bool> CreateFormControl() => new FormCheckBox { Caption = LabelText, HintText = TooltipText };
}

internal partial class BmsSkinFormSlider<T> : BmsSkinFormSetting<T>
    where T : struct, INumber<T>, IMinMaxValue<T>
{
    protected virtual bool DisplayAsPercentage => false;

    protected override IHasCurrentValue<T> CreateFormControl() => new FormSliderBar<T>
    {
        Caption = LabelText,
        HintText = TooltipText,
        KeyboardStep = float.CreateChecked(((BindableNumber<T>)Current).Precision),
        DisplayAsPercentage = DisplayAsPercentage
    };
}

internal sealed partial class BmsSkinFormPercentageSlider : BmsSkinFormSlider<float>
{
    protected override bool DisplayAsPercentage => true;
}
