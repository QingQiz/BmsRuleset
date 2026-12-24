using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Graphics.UserInterface;
using osu.Framework.Input;
using osu.Framework.Localisation;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.UserInterface;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Rulesets.BmsRuleset.Localisation;
using osu.Game.Rulesets.BmsRuleset.UI.Skinning.Embedded;
using osuTK;

namespace osu.Game.Rulesets.BmsRuleset.UI.Settings.Components;

internal static partial class BmsSkinEditorControls
{
    internal static Drawable WithCaptionActions<T>(this IHasCurrentValue<T> control, OsuColour colours, LocalisableString applyLabel = default, Action? apply = null)
    {
        var drawable = (Drawable)control;
        var value = control.Current;
        drawable.OnLoadComplete += _ =>
        {
            var caption = findCaption(drawable)!;
            caption.OnLoadComplete += _ =>
            {
                var text = (OsuTextFlowContainer)getInternalChildren(caption).Single();
                var resetButton = new CaptionActionButton
                {
                    Size = new Vector2(16),
                    // Match the question mark inside the help circle while keeping the full hit target.
                    IconScale = new Vector2(0.34f),
                    Icon = FontAwesome.Solid.Undo,
                    IconColour = colours.BlueLight,
                    TooltipText = BmsStrings.SkinEditorRestoreDefault,
                    Action = () =>
                    {
                        // Commit a focused number field before resetting it.
                        drawable.FindClosestParent<IFocusManager>()!.ChangeFocus(null);
                        value.SetDefault();
                    }
                };

                resetButton.Add(new Circle
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    Size = new Vector2(11),
                    Depth = 1,
                    Colour = colours.Gray4
                });

                var actions = new CaptionActions
                {
                    AutoSizeAxes = Axes.Both,
                    Direction = FillDirection.Horizontal,
                    Children = [resetButton]
                };

                if (apply != null)
                {
                    actions.Add(new CaptionActionButton
                    {
                        Size = new Vector2(16),
                        IconScale = new Vector2(0.58f),
                        Icon = FontAwesome.Regular.Clone,
                        TooltipText = applyLabel,
                        Action = () =>
                        {
                            drawable.FindClosestParent<IFocusManager>()!.ChangeFocus(null);
                            apply();
                        }
                    });
                }

                updateReset();
                value.ValueChanged += _ => updateReset();
                value.DefaultChanged += _ => updateReset();
                value.DisabledChanged += _ => updateReset();

                // Use the caption's text flow so the actions follow the help icon even when a translation wraps.
                text.AddArbitraryDrawable(actions);
                return;

                void updateReset()
                {
                    var canReset = !value.IsDefault && !value.Disabled;
                    resetButton.Alpha = canReset ? 1 : 0;
                    resetButton.Enabled.Value = canReset;
                }
            };
        };
        return drawable;
    }

    private sealed partial class CaptionActions : FillFlowContainer<IconButton>, IHasLineBaseHeight
    {
        // FormFieldCaption draws its 10-unit help icon one unit below the baseline.
        public float LineBaseHeight => DrawHeight > 0 ? DrawHeight / 2 + 4 : 0;
    }

    private sealed partial class CaptionActionButton : IconButton
    {
        public override bool HandlePositionalInput => Enabled.Value && base.HandlePositionalInput;
    }

    private static FormFieldCaption? findCaption(Drawable drawable)
    {
        if (drawable is FormFieldCaption caption)
            return caption;

        if (drawable is CompositeDrawable composite)
        {
            foreach (var child in getInternalChildren(composite))
            {
                if (findCaption(child) is { } found)
                    return found;
            }
        }

        return null;
    }

    // Form controls construct their captions privately and expose no caption accessory slot.
    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "get_InternalChildren")]
    private static extern IReadOnlyList<Drawable> getInternalChildren(CompositeDrawable drawable);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "ChangeInternalChildDepth")]
    private static extern void changeInternalChildDepth(CompositeDrawable parent, Drawable child, float depth);

    internal static FormDropdown<string> CreateImageDropdown(IReadOnlyDictionary<string, string> files, string selected, LocalisableString caption, LocalisableString defaultLabel)
        => new Dropdown<string>(key =>
        {
            if (string.IsNullOrEmpty(key))
                return defaultLabel;
            var selection = BmsSkinImageFiles.Parse(key);
            var name = files.GetValueOrDefault(key, selection.Name);
            return selection.Kind == BmsSkinImageFiles.ImageKind.Animation ? BmsStrings.SkinImageSequence(name) : name;
        })
        {
            Caption = caption,
            AlwaysShowSearchBar = true,
            // Keep the saved selection editable even if the current skin no longer contains the file.
            Items = files.Keys.Prepend(string.Empty).Append(selected).Distinct(StringComparer.Ordinal),
        };

    internal sealed partial class Dropdown<T>(Func<T, LocalisableString> name) : FormDropdown<T>
    {
        protected override void LoadComplete()
        {
            base.LoadComplete();

            // The header's last child is its full-area click handler. Give the caption buttons priority.
            changeInternalChildDepth(Header, getInternalChildren(Header)[^1], 1);
        }

        protected override LocalisableString GenerateItemText(T item) => name(item);
    }
}
