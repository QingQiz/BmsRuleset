using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Newtonsoft.Json;
using Realms;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.UserInterface;
using osu.Framework.Screens;
using osu.Framework.Threading;
using osu.Game.Beatmaps;
using osu.Game.Database;
using osu.Game.Localisation;
using osu.Game.Overlays.SkinEditor;
using osu.Game.Rulesets.BmsRuleset.UI.Result;
using osu.Game.Rulesets.BmsRuleset.UI.SongSelect;
using osu.Game.Scoring;
using osu.Game.Screens.Edit;
using osu.Game.Screens.RankingV2;
using osu.Game.Screens.Select;
using osu.Game.Skinning;
using osuTK;

namespace osu.Game.Rulesets.BmsRuleset.UI.Skinning;

internal static class BmsSkinEditorPatcher
{
    private const string harmony_id = "osu.Game.Rulesets.BmsRuleset.SkinEditor";
    private static readonly object install_lock = new();

    private static FieldInfo? contentField;
    private static FieldInfo? selectedTargetField;
    private static PropertyInfo? schedulerProperty;

    internal static bool IsInstalled { get; private set; }

    internal static void InstallOnce()
    {
        lock (install_lock)
        {
            if (IsInstalled)
                return;

            var harmony = new Harmony(harmony_id);

            try
            {
                var previewAction = typeof(SkinEditorOverlay).GetNestedTypes(BindingFlags.NonPublic)
                    .SelectMany(type => AccessTools.GetDeclaredMethods(type))
                    .SingleOrDefault(method => method.Name.StartsWith("<presentGameplay>b__", StringComparison.Ordinal)
                                               && method.ReturnType == typeof(void)
                                               && method.GetParameters() is [{ ParameterType: var parameterType }] && parameterType == typeof(IScreen));
                var updateTarget = AccessTools.Method(typeof(SkinEditor), nameof(SkinEditor.UpdateTargetScreen), [typeof(Drawable)]);
                contentField = AccessTools.Field(typeof(SkinEditor), "content");
                selectedTargetField = AccessTools.Field(typeof(SkinEditor), "selectedTarget");
                schedulerProperty = AccessTools.Property(typeof(Drawable), "Scheduler");

                if (previewAction == null || updateTarget == null || contentField?.FieldType != typeof(Container)
                    || selectedTargetField?.FieldType != typeof(Bindable<GlobalSkinnableContainerLookup?>)
                    || schedulerProperty?.PropertyType != typeof(Scheduler))
                    throw new InvalidOperationException("Incompatible skin editor preview or target members.");

                harmony.Patch(previewAction, transpiler: new HarmonyMethod(typeof(BmsSkinEditorPatcher), nameof(previewTranspiler)));
                harmony.Patch(AccessTools.Method(typeof(SkinEditorOverlay), nameof(SkinEditorOverlay.PresentResults)),
                    prefix: new HarmonyMethod(typeof(BmsSkinEditorPatcher), nameof(previewResultsPrefix)));
                harmony.Patch(updateTarget,
                    transpiler: new HarmonyMethod(typeof(BmsSkinEditorPatcher), nameof(updateTargetTranspiler)),
                    postfix: new HarmonyMethod(typeof(BmsSkinEditorPatcher), nameof(updateTargetPostfix)));
                harmony.Patch(AccessTools.Method(typeof(Skin), nameof(Skin.UpdateDrawableTarget)),
                    prefix: new HarmonyMethod(typeof(BmsSkinEditorPatcher), nameof(updateLayoutPrefix)));
                harmony.Patch(AccessTools.Method(typeof(Skin), nameof(Skin.ResetDrawableTarget)),
                    prefix: new HarmonyMethod(typeof(BmsSkinEditorPatcher), nameof(resetLayoutPrefix)));
                harmony.Patch(AccessTools.Method(typeof(SkinnableContainer), nameof(SkinnableContainer.Reload), Type.EmptyTypes),
                    prefix: new HarmonyMethod(typeof(BmsSkinEditorPatcher), nameof(reloadLayoutPrefix)));
                harmony.Patch(AccessTools.Method(typeof(SkinComponentToolbox), "attemptAddComponent", [typeof(Type)]),
                    prefix: new HarmonyMethod(typeof(BmsSkinEditorPatcher), nameof(componentPrefix)));
                harmony.Patch(AccessTools.Method(typeof(SkinEditor), "Copy", Type.EmptyTypes),
                    prefix: new HarmonyMethod(typeof(BmsSkinEditorPatcher), nameof(copyCardsPrefix)));
                harmony.Patch(AccessTools.Method(typeof(SkinEditor), "placeComponent", [typeof(ISerialisableDrawable), typeof(bool)]),
                    prefix: new HarmonyMethod(typeof(BmsSkinEditorPatcher), nameof(placeCardPrefix)));
                harmony.Patch(AccessTools.Method(typeof(SkinSelectionHandler), "GetContextMenuItemsForSelection"),
                    postfix: new HarmonyMethod(typeof(BmsSkinEditorPatcher), nameof(resetMenuPostfix)));
                IsInstalled = true;
            }
            catch (Exception exception)
            {
                harmony.UnpatchAll(harmony_id);
                BmsLogger.Error(exception, "Failed to install BMS skin editor compatibility patch.");
            }
        }
    }

    internal static ScoreInfo? FindPreviewScore(RealmAccess realm, string ruleset, string beatmapHash) => realm.Run(r =>
    {
        // Converted plays belong to the score's ruleset, even when the beatmap is native to another mode.
        var scores = r.All<ScoreInfo>()
                      .Filter("Ruleset.ShortName == $0 && BeatmapInfo.BeatmapSet.DeletePending == false", ruleset)
                      .Where(s => !s.DeletePending && !string.IsNullOrEmpty(s.Hash))
                      .OrderByDescending(s => s.Date);
        return (scores.FirstOrDefault(s => s.BeatmapHash == beatmapHash) ?? scores.FirstOrDefault())?.Detach();
    });

    // ReSharper disable InconsistentNaming
    private static bool previewResultsPrefix(SkinEditorOverlay __instance)
    {
        var dependencies = __instance.Dependencies;
        if (!dependencies.TryGet<OsuGame>(out var game))
            return true;

        if (__instance.State.Value != Visibility.Visible || game.ScreenStack.CurrentScreen is BmsResultsScreen or IResultsScreenV2)
            return false;

        // Choose before leaving the current screen. PresentScore switches the active ruleset to match
        // the score, so falling back to an unrelated score would also change the layout being edited.
        var ruleset = dependencies.Get<IBindable<RulesetInfo>>().Value;
        var beatmap = dependencies.Get<IBindable<WorkingBeatmap>>().Value;
        var score = FindPreviewScore(dependencies.Get<RealmAccess>(), ruleset.ShortName, beatmap.BeatmapInfo.Hash);
        if (score != null)
        {
            game.PerformFromScreen(screen =>
            {
                if (__instance.State.Value == Visibility.Visible && screen is not (BmsResultsScreen or IResultsScreenV2))
                    game.PresentScore(score);
            }, [typeof(BmsResultsScreen), typeof(IResultsScreenV2)]);
        }

        return false;
    }

    private static bool updateLayoutPrefix(Skin __instance, SkinnableContainer targetContainer)
    {
        if (targetContainer is not BmsResultLayout layout || layout.HasEdits)
            return true;

        // Undoing the first edit after a manual save must restore responsive layout on disk too.
        if (layout.ComponentsLoaded && __instance.LayoutInfos.TryGetValue(layout.Lookup.Lookup, out var layouts))
            layouts.Reset(layout.Lookup.Ruleset);
        return false;
    }

    private static bool componentPrefix(SkinnableContainer ___target, Type type)
        => ___target is BmsResultLayout layout ? layout.AllowsComponent(type) : !typeof(BmsResultCard).IsAssignableFrom(type);

    private static bool copyCardsPrefix(SkinEditor __instance)
    {
        if (!__instance.SelectedComponents.OfType<BmsResultCard>().Any())
            return true;

        // Paste records undo immediately, possibly before the target has replay charts to measure.
        // Store the same grid-relative bounds as history and skins while the source is still available.
        __instance.Dependencies.Get<EditorClipboard>().Content.Value =
            JsonConvert.SerializeObject(__instance.SelectedComponents.Select(BmsResultCard.SaveLayout));
        return false;
    }

    private static bool placeCardPrefix(SkinEditor __instance, Drawable ___targetScreen, ISerialisableDrawable component, bool applyDefaults, ref bool __result)
    {
        // Clipboard placement bypasses the toolbox.
        var layout = (___targetScreen as BmsResultsScreen)?.ResultLayout;
        if (layout != null ? !layout.AllowsComponent(component.GetType()) || !component.CanBePlaced(layout.Components) : component is BmsResultCard)
        {
            ((Drawable)component).Dispose();
            return false;
        }

        if (component is not BmsResultCard card)
            return true;

        // Native placement recalculates the anchor in absolute coordinates. Cards are still
        // grid-relative until their panel measures them, including when pasted into another scene.
        if (applyDefaults)
            card.Position = new Vector2(20 * layout!.Components.Count(c => c.GetType() == card.GetType()));
        layout!.Add(card);
        __instance.SelectedComponents.Add(card);
        __result = true;
        return false;
    }

    private static IEnumerable<MenuItem> resetMenuPostfix(IEnumerable<MenuItem> items, SkinSelectionHandler __instance)
    {
        var editor = __instance.Dependencies.Get<SkinEditor>();
        var hasCards = editor.SelectedComponents.OfType<BmsResultCard>().Any();
        foreach (var item in items)
        {
            var position = item.Text.Value.Equals(SkinEditorStrings.ResetPosition);
            if (hasCards && (position || item.Text.Value.Equals(SkinEditorStrings.ResetScale)))
            {
                // Preserve native reset behaviour for mixed selections. BMS cards have a
                // non-zero grid origin and absolute dimensions that also need restoring.
                var reset = item.Action.Value!;
                item.Action.Value = () =>
                {
                    editor.BeginChange();
                    try
                    {
                        reset();
                        foreach (var card in editor.SelectedComponents.OfType<BmsResultCard>())
                        {
                            if (position)
                                card.ResetPosition();
                            else
                                card.ResetScale();
                        }
                    }
                    finally
                    {
                        editor.EndChange();
                    }
                };
            }

            yield return item;
        }
    }

    private static bool resetLayoutPrefix(Skin __instance, SkinnableContainer targetContainer)
    {
        var lookup = targetContainer.Lookup;
        if (lookup.Lookup != GlobalSkinnableContainers.Results)
            return true;

        // Upstream removes the entire Results group. Keep sibling layouts in both directions,
        // including when the player resets the native global results screen.
        if (!__instance.LayoutInfos.TryGetValue(lookup.Lookup, out var layouts)
            || (targetContainer is not BmsResultLayout && !layouts.DrawableInfo.Keys.Any(BmsResultLayout.IsLayoutKey)))
            return true;

        layouts.Reset(lookup.Ruleset);
        return false;
    }

    private static bool reloadLayoutPrefix(SkinnableContainer __instance)
    {
        if (__instance is not BmsResultLayout layout)
            return true;

        layout.LoadLayout();
        return false;
    }
    // ReSharper restore InconsistentNaming

    private static IEnumerable<CodeInstruction> previewTranspiler(IEnumerable<CodeInstruction> instructions)
    {
        var replacements = 0;

        foreach (var instruction in instructions)
        {
            if (instruction.opcode == OpCodes.Isinst && Equals(instruction.operand, typeof(SoloSongSelect)))
            {
                instruction.opcode = OpCodes.Call;
                instruction.operand = AccessTools.Method(typeof(BmsSkinEditorPatcher), nameof(asSoloSongSelect));
                replacements++;
            }

            yield return instruction;
        }

        if (replacements != 1)
            throw new InvalidOperationException($"Expected one skin editor song-select check, found {replacements}.");
    }

    // Resetting the ruleset on our song select synchronously replaces the screen used to push the preview.
    private static IScreen? asSoloSongSelect(IScreen screen) => screen is SoloSongSelect or BmsSoloSongSelect ? screen : null;

    private static IEnumerable<CodeInstruction> updateTargetTranspiler(IEnumerable<CodeInstruction> instructions)
    {
        var childGetter = AccessTools.PropertyGetter(typeof(Container<Drawable>), nameof(Container<Drawable>.Child));
        var replacements = 0;

        foreach (var instruction in instructions)
        {
            if (instruction.Calls(childGetter))
            {
                instruction.opcode = OpCodes.Call;
                instruction.operand = AccessTools.Method(typeof(BmsSkinEditorPatcher), nameof(getChildOrDefault));
                replacements++;
            }

            yield return instruction;
        }

        if (replacements != 1)
            throw new InvalidOperationException($"Expected one skin editor content access, found {replacements}.");
    }

    // Target changes can arrive again before the scheduled blueprint rebuild has filled the container.
    private static Drawable? getChildOrDefault(Container<Drawable> container) => container.Children.Count == 0 ? null : container.Child;

    // ReSharper disable once InconsistentNaming
    private static void updateTargetPostfix(SkinEditor __instance)
    {
        if (contentField?.GetValue(__instance) is Container { Children.Count: 0 }
            && schedulerProperty?.GetValue(__instance) is Scheduler scheduler)
            scheduler.AddOnce(refreshEmptyTarget, __instance);
    }

    private static void refreshEmptyTarget(SkinEditor editor)
    {
        // Keeping the same layer lookup doesn't trigger the upstream binding after its blueprints are cleared.
        if (contentField?.GetValue(editor) is Container { Children.Count: 0 }
            && selectedTargetField?.GetValue(editor) is Bindable<GlobalSkinnableContainerLookup?> selectedTarget)
            selectedTarget.TriggerChange();
    }
}
