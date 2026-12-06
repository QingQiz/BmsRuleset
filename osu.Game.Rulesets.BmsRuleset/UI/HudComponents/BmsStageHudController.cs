using System;
using System.Collections.Specialized;
using System.Linq;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Primitives;
using osu.Game.Rulesets.BmsRuleset.UI.Gameplay;
using osu.Game.Rulesets.BmsRuleset.BmsParser;
using osu.Game.Rulesets.BmsRuleset.UI.Skinning.Configuration;
using osu.Game.Skinning;
using osuTK;

namespace osu.Game.Rulesets.BmsRuleset.UI.HudComponents;

internal sealed partial class BmsStageHudController : Component
{
    private readonly BmsPlayfield playfield;

    private BmsStageHud? stageHud;
    private ISerialisableDrawableContainer? stageHudContainer;
    private BmsStageHud? removedStageHud;
    private bool ensuringStageHud;

    private BmsStageHud? cachedTransformHud;
    private Drawable? cachedTransformParent;
    private Quad cachedHudQuad;
    private Quad cachedPlayfieldQuad;
    private Vector2 cachedPlayfieldDrawSize;
    private float cachedContentScale;
    private float cachedFullWidth;
    private bool stageTransformCacheValid;
    private bool stageTransformInvalid;

    private BmsStageHud? cachedOffsetRangeHud;
    private float cachedSkinPosition;
    private float cachedSkinLightPosition;
    private float cachedStageHeight;
    private bool offsetRangeCacheValid;

    public BmsStageHudController(BmsPlayfield playfield)
    {
        this.playfield = playfield;
        AlwaysPresent = true;
    }

    protected override void Update()
    {
        base.Update();
        updateHudGeometry();
    }

    internal void Register(BmsStageHud hud, ISerialisableDrawableContainer? container = null)
    {
        if (container != null)
            RegisterContainer(container);

        scheduleStageHudSingleton();
        applyHud(hud);
    }

    private void applyHud(BmsStageHud hud)
    {
        hud.UseLayout(playfield.LayoutVariant);
        stageHud = hud;
        invalidateCaches();

        // Width used to be stored relative to the skin editor canvas, which differs from the gameplay canvas.
        // Such values are unusably small as absolute widths and must be rebuilt from the current Stage.
        if (stageHud.Width is > 0 and <= 1)
            stageHud.ApplyAutomaticSize(new Vector2(0, stageHud.Height));

        SetNoteHeightScale(hud.NoteHeightScale.Value);
        playfield.RefreshStageSkin();
        updateHudGeometry();
        SetHitTargetPositionOffset(hud.JudgementLineOffset.Value);
        SetLightPositionOffset(hud.LightPositionOffset.Value);
    }

    internal BmsStageStyle GetStageStyle(BmsLayoutVariant layout) => stageHud?.GetStageStyle(layout) ?? new BmsStageStyle();

    internal void RefreshStageStyle() => playfield.RefreshStageSkin();

    internal void SetHitTargetPositionOffset(float offset) => playfield.Stage.SetHitTargetPositionOffset(offset);

    internal void SetLightPositionOffset(float offset) => playfield.Stage.SetLightPositionOffset(offset);

    internal void SetNoteHeightScale(float scale) => playfield.Stage.SetNoteHeightScale(scale);

    internal void Unregister(BmsStageHud hud)
    {
        // HUD disposal can run on the asynchronous disposal queue while gameplay is still updating.
        Schedule(() =>
        {
            if (stageHud != hud)
                return;

            stageHud = null;
            invalidateCaches();
            playfield.Stage.SetHitTargetPositionOffset(0);
            playfield.Stage.SetLightPositionOffset(0);
            playfield.Stage.SetNoteHeightScale(1);
            playfield.Stage.ClearHudTransform();
            playfield.RefreshStageSkin();
        });
    }

    internal void RegisterContainer(ISerialisableDrawableContainer container)
    {
        if (stageHudContainer == container)
        {
            scheduleStageHudSingleton();
            return;
        }

        unregisterContainer();

        stageHudContainer = container;
        stageHudContainer.Components.CollectionChanged += onComponentsChanged;

        if (stageHudContainer is SkinnableContainer skinnableContainer)
            skinnableContainer.OnComponentsLoaded += onComponentsLoaded;

        scheduleStageHudSingleton();
    }

    protected override void Dispose(bool isDisposing)
    {
        unregisterContainer();
        playfield.Stage.SetHitTargetPositionOffset(0);
        playfield.Stage.SetLightPositionOffset(0);
        playfield.Stage.SetNoteHeightScale(1);
        playfield.Stage.ClearHudTransform();

        base.Dispose(isDisposing);
    }

    private void ensureStageHudSingleton()
    {
        if (stageHudContainer == null || ensuringStageHud || !stageHudContainerLoaded)
            return;

        ensuringStageHud = true;

        try
        {
            var huds = stageHudContainer.Components.OfType<BmsStageHud>().ToArray();

            if (huds.Length == 0)
            {
                var replacement = removedStageHud?.CreateResetForLayout(playfield.LayoutVariant) ?? new BmsStageHud();
                removedStageHud = null;
                stageHudContainer.Add(replacement);
                return;
            }

            removedStageHud = null;
            var keeper = huds[0];

            foreach (var duplicate in huds.Where(hud => hud != keeper).ToArray())
                stageHudContainer.Remove(duplicate, true);

            applyHud(keeper);
        }
        finally
        {
            ensuringStageHud = false;
        }
    }

    private bool stageHudContainerLoaded => stageHudContainer is not SkinnableContainer skinnableContainer || skinnableContainer.ComponentsLoaded;

    private void updateHudGeometry()
    {
        var fullWidth = stageHud != null ? playfield.Stage.FullLayoutWidth : 0;
        tryInitialiseHudSize(fullWidth);
        updateStageTransform(fullWidth);
        updatePositionOffsetRanges();
    }

    // Registration can run during asynchronous layout loading while the previous content is being disposed.
    // Deferring repair keeps child mutations on the update thread after SkinnableContainer has swapped content.
    private void scheduleStageHudSingleton() => Scheduler.AddOnce(ensureStageHudSingleton);

    private void onComponentsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.OldItems?.OfType<BmsStageHud>().Any(hud => hud == stageHud) == true)
        {
            stageHud = null;
            invalidateCaches();
            playfield.Stage.SetHitTargetPositionOffset(0);
            playfield.Stage.SetLightPositionOffset(0);
            playfield.Stage.SetNoteHeightScale(1);
            playfield.Stage.ClearHudTransform();
        }

        if (e.Action == NotifyCollectionChangedAction.Remove
            && stageHudContainer?.Components.OfType<BmsStageHud>().Any() == false
            && e.OldItems?.OfType<BmsStageHud>().FirstOrDefault() is { } removed)
        {
            // Deleting the handle resets the current layout, not layouts which are not being edited.
            removedStageHud = removed;

            // The replacement's automatic size must be measured from the restored skin geometry.
            playfield.RefreshStageSkin();
        }

        // SkinnableContainer clears its component list before marking a reload as incomplete.
        // The loaded callback is the stable point at which to repair the freshly loaded layout.
        if (e.Action == NotifyCollectionChangedAction.Reset && stageHudContainer is SkinnableContainer)
        {
            removedStageHud = null;
            return;
        }

        scheduleStageHudSingleton();
    }

    private void onComponentsLoaded(Drawable drawable) => scheduleStageHudSingleton();

    private void unregisterContainer()
    {
        if (stageHudContainer == null)
            return;

        stageHudContainer.Components.CollectionChanged -= onComponentsChanged;

        if (stageHudContainer is SkinnableContainer skinnableContainer)
            skinnableContainer.OnComponentsLoaded -= onComponentsLoaded;

        stageHudContainer = null;
        removedStageHud = null;
        invalidateCaches();
    }

    private void tryInitialiseHudSize(float fullWidth)
    {
        if (stageHud?.Parent == null)
            return;

        var parentSize = stageHud.Parent.ChildSize;

        if (!isFiniteAndPositive(parentSize.Y))
            return;

        if (stageHud.Size.X > 0 && stageHud.Size.Y > 0)
            return;

        var stage = playfield.Stage;
        if (!stage.HasCurrentLayout)
            return;

        var stageQuad = stage.ScreenSpaceDrawQuad;
        var topLeft = stageHud.Parent.ToLocalSpace(stageQuad.TopLeft);
        var topRight = stageHud.Parent.ToLocalSpace(stageQuad.TopRight);
        var bottomLeft = stageHud.Parent.ToLocalSpace(stageQuad.BottomLeft);
        var nativeSize = new Vector2(
            Vector2.Distance(topLeft, topRight),
            Vector2.Distance(topLeft, bottomLeft));

        if (!isFiniteAndPositive(nativeSize.X) || !isFiniteAndPositive(nativeSize.Y))
            return;

        stageHud.ApplyAutomaticSize(new Vector2(
            stageHud.Size.X > 0 ? stageHud.Size.X : nativeSize.X * fullWidth / stage.DrawWidth,
            stageHud.Size.Y > 0 ? stageHud.Size.Y : nativeSize.Y / parentSize.Y));
    }

    private void updateStageTransform(float fullWidth)
    {
        if (stageHud?.Parent == null || playfield.DrawWidth <= 0 || playfield.DrawHeight <= 0)
        {
            if (!stageTransformInvalid)
            {
                playfield.Stage.ClearHudTransform();
                stageTransformInvalid = true;
            }

            stageTransformCacheValid = false;
            return;
        }

        stageTransformInvalid = false;
        var hud = stageHud;
        var parent = hud.Parent;
        var hudQuad = stageHud.ScreenSpaceDrawQuad;
        var playfieldQuad = playfield.ScreenSpaceDrawQuad;
        var playfieldDrawSize = playfield.DrawSize;
        var contentScale = Math.Abs(hud.Scale.Y);

        if (stageTransformCacheValid
            && cachedTransformHud == hud
            && cachedTransformParent == parent
            && cachedHudQuad.Equals(hudQuad)
            && cachedPlayfieldQuad.Equals(playfieldQuad)
            && cachedPlayfieldDrawSize == playfieldDrawSize
            && cachedContentScale == contentScale
            && cachedFullWidth == fullWidth)
            return;

        cachedTransformHud = hud;
        cachedTransformParent = parent;
        cachedHudQuad = hudQuad;
        cachedPlayfieldQuad = playfieldQuad;
        cachedPlayfieldDrawSize = playfieldDrawSize;
        cachedContentScale = contentScale;
        cachedFullWidth = fullWidth;
        stageTransformCacheValid = true;

        var topLeft = playfield.ToLocalSpace(hudQuad.TopLeft);
        var topRight = playfield.ToLocalSpace(hudQuad.TopRight);
        var bottomLeft = playfield.ToLocalSpace(hudQuad.BottomLeft);
        var localSize = new Vector2(
            Vector2.Distance(topLeft, topRight),
            Vector2.Distance(topLeft, bottomLeft));
        var localCentre = playfield.ToLocalSpace(hudQuad.Centre);

        applyStageTransform(localSize, localCentre, contentScale, fullWidth);
    }

    internal void ApplyStageTransform(Vector2 localSize, Vector2 localCentre)
    {
        invalidateCaches();
        var contentScale = Math.Abs(stageHud?.Scale.Y ?? 0);
        applyStageTransform(localSize, localCentre, contentScale, playfield.Stage.FullLayoutWidth);
    }

    private void applyStageTransform(Vector2 localSize, Vector2 localCentre, float contentScale, float fullWidth)
    {
        var scale = new Vector2(localSize.X / fullWidth, contentScale);
        var viewportHeight = localSize.Y / contentScale;

        if (!isFiniteAndPositive(scale.X) || !isFiniteAndPositive(scale.Y) || !isFiniteAndPositive(viewportHeight))
        {
            playfield.Stage.ClearHudTransform();
            return;
        }

        // Corner resizing changes Drawable.Scale, while edge resizing changes Width or Height.
        // Keeping those independent avoids transform drift across arbitrary resize sequences.
        playfield.Stage.SetHudTransform(localCentre - playfield.DrawSize * 0.5f, scale, viewportHeight);
    }

    private void updatePositionOffsetRanges()
    {
        if (stageHud == null)
            return;

        var skinPosition = playfield.Stage.SkinHitTargetPosition;
        var stageHeight = playfield.Stage.HasHudTransform
            ? playfield.Stage.HudViewportHeight
            : playfield.Stage.DrawHeight;

        if (!float.IsFinite(skinPosition) || !isFiniteAndPositive(stageHeight))
            return;

        var skinLightPosition = playfield.Stage.SkinLightPosition;

        if (offsetRangeCacheValid
            && cachedOffsetRangeHud == stageHud
            && cachedSkinPosition == skinPosition
            && cachedSkinLightPosition == skinLightPosition
            && cachedStageHeight == stageHeight)
            return;

        cachedOffsetRangeHud = stageHud;
        cachedSkinPosition = skinPosition;
        cachedSkinLightPosition = skinLightPosition;
        cachedStageHeight = stageHeight;
        offsetRangeCacheValid = true;

        stageHud.SetJudgementLineOffsetRange(-skinPosition, stageHeight - skinPosition);
        stageHud.SetLightPositionOffsetRange(-skinLightPosition, stageHeight - skinLightPosition);
    }

    private void invalidateCaches()
    {
        stageTransformCacheValid = false;
        offsetRangeCacheValid = false;
    }

    private static bool isFiniteAndPositive(float value) => float.IsFinite(value) && value > 0;
}
