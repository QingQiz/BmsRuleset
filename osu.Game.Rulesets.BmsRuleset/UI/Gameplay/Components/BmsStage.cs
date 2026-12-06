using System;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Extensions.ObjectExtensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Game.Rulesets.BmsRuleset.BmsParser;
using osu.Game.Rulesets.BmsRuleset.UI.Skinning.Components;
using osu.Game.Rulesets.BmsRuleset.UI.Skinning.Configuration;
using osu.Game.Rulesets.BmsRuleset.UI.Skinning.Embedded;
using osu.Game.Skinning;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Rulesets.BmsRuleset.UI.Gameplay.Components;

public sealed partial class BmsStage : CompositeDrawable
{
    public const float HIT_TARGET_POSITION = 80;
    internal const float DEFAULT_BAR_LINE_HEIGHT = 1;
    internal static readonly Color4 DEFAULT_BAR_LINE_COLOUR = Color4.White.Opacity(0.35f);

    public IBmsColumn[] Columns { get; }

    public BmsMeasureLineContainer MeasureLineArea { get; }

    internal Container ColumnArea { get; }

    /// <summary>
    /// Whether the Stage width can be measured after applying the current skin. An explicit width is available immediately.
    /// </summary>
    internal bool HasCurrentLayout => (AutoSizeAxes & Axes.X) == 0 || hasCompletedAutoSize;

    internal float FullLayoutWidth
    {
        get
        {
            var width = DrawWidth;

            // HS reflows the remaining columns, but both modes use the same horizontal scale.
            foreach (var column in Columns)
            {
                if (column.Hidden)
                    width += ((Drawable)column).LayoutSize.X;
            }

            return width;
        }
    }

    public float HitTargetPosition => hitTargetPosition.Value;

    public float BarLineHeight => barLineHeight.Value;

    public Color4 BarLineColour => barLineColour.Value;

    internal Vector2 PositionOffset { get; private set; }

    internal bool HasHudTransform { get; private set; }

    internal float HudViewportHeight { get; private set; }

    internal float SkinHitTargetPosition { get; private set; } = HIT_TARGET_POSITION;

    internal float HitTargetPositionOffset { get; private set; }

    internal float SkinLightPosition { get; private set; }

    internal float LightPositionOffset { get; private set; }

    internal float NoteHeightScale { get; private set; } = 1;

    internal event Action<float>? SkinHitTargetPositionChanged;

    internal event Action<float>? LightPositionOffsetChanged;

    private readonly BmsPlayfield playfield;
    private float heightBeforeHudTransform;

    /// <summary>Whether the column flow and Stage autosize have run since the last skin refresh.</summary>
    private bool hasCompletedAutoSize;

    internal void SetHudTransform(Vector2 offset, Vector2 scale, float viewportHeight)
    {
        var height = (RelativeSizeAxes & Axes.Y) != 0
            ? viewportHeight / Math.Max(1, playfield.DrawHeight)
            : viewportHeight;

        if (HasHudTransform
            && PositionOffset == offset
            && Scale == scale
            && HudViewportHeight == viewportHeight
            && Height == height)
            return;

        if (!HasHudTransform)
            heightBeforeHudTransform = Height;

        if (PositionOffset != offset)
            PositionOffset = offset;
        if (Scale != scale)
            Scale = scale;
        if (HudViewportHeight != viewportHeight)
            HudViewportHeight = viewportHeight;
        if (Height != height)
            Height = height;

        HasHudTransform = true;
        updateStageCentre();
    }

    internal void ClearHudTransform()
    {
        // The HUD controller is a sibling and can outlive the stage during recursive disposal.
        if (IsDisposed)
            return;

        PositionOffset = Vector2.Zero;

        if (HasHudTransform)
            Height = heightBeforeHudTransform;

        HudViewportHeight = 0;
        HasHudTransform = false;
        updateStageCentre();
    }

    private readonly BindableFloat hitTargetPosition = new(HIT_TARGET_POSITION);
    private readonly BindableFloat barLineHeight = new(DEFAULT_BAR_LINE_HEIGHT);
    private readonly Bindable<Color4> barLineColour = new(DEFAULT_BAR_LINE_COLOUR);
    private readonly SkinnableDrawable hitTarget;

    private readonly FillFlowContainer keyAreaOverNotesLayer = new()
    {
        RelativeSizeAxes = Axes.Y,
        AutoSizeAxes = Axes.X,
        Direction = FillDirection.Horizontal,
    };

    // Stage-level flow mirroring columnFlow; holds each column's HitExplosionArea so hit explosions
    // render in front of (not behind) the stage hitTarget. Width/margin are synced to the columns
    // each frame so the flow lays the areas out exactly over their columns (no manual positioning).
    private readonly FillFlowContainer hitExplosionLayer = new()
    {
        RelativeSizeAxes = Axes.Y,
        AutoSizeAxes = Axes.X,
        Direction = FillDirection.Horizontal,
    };

    private readonly FillFlowContainer columnLightLayer = new()
    {
        RelativeSizeAxes = Axes.Y,
        AutoSizeAxes = Axes.X,
        Direction = FillDirection.Horizontal,
    };

    private readonly FillFlowContainer columnBackgroundLayer = new()
    {
        RelativeSizeAxes = Axes.Y,
        AutoSizeAxes = Axes.X,
        Direction = FillDirection.Horizontal,
    };

    private readonly SkinnableDrawable[] columnBackgrounds;
    private readonly SkinnableDrawable[] columnLights;
    private readonly ColumnLayoutState[] columnBackgroundStates;
    private readonly ColumnLayoutState[] columnLightStates;
    private readonly ColumnLayoutState[] keyAreaStates;
    private readonly ColumnLayoutState[] hitExplosionAreaStates;

    private readonly BmsLayoutVariant layoutVariant;

    [Resolved]
    private ISkinSource skin { get; set; } = null!;

    public BmsStage(BmsPlayfield playfield)
    {
        this.playfield = playfield;
        layoutVariant = playfield.LayoutVariant;

        RelativeSizeAxes = Axes.Y;
        AutoSizeAxes = Axes.X;
        Anchor = Anchor.Centre;
        Origin = Anchor.Centre;

        Columns = new IBmsColumn[playfield.TotalColumns];
        columnBackgrounds = new SkinnableDrawable[playfield.TotalColumns];
        columnLights = new SkinnableDrawable[playfield.TotalColumns];
        columnBackgroundStates = new ColumnLayoutState[playfield.TotalColumns];
        columnLightStates = new ColumnLayoutState[playfield.TotalColumns];
        keyAreaStates = new ColumnLayoutState[playfield.TotalColumns];
        hitExplosionAreaStates = new ColumnLayoutState[playfield.TotalColumns];

        var columnFlow = new FillFlowContainer
        {
            RelativeSizeAxes = Axes.Y,
            AutoSizeAxes = Axes.X,
            Direction = FillDirection.Horizontal,
        };

        // A shared mask preserves stage-bound clipping without forcing a separate draw boundary per column.
        ColumnArea = new Container
        {
            RelativeSizeAxes = Axes.Y,
            AutoSizeAxes = Axes.X,
            Masking = true,
            Child = columnFlow,
        };
        InternalChildren =
        [
            new SkinnableDrawable(new BmsSkinComponentLookup(BmsSkinComponents.StageBackground, layoutVariant))
            {
                RelativeSizeAxes = Axes.Both,
            },
            columnBackgroundLayer,
            hitTarget = new SkinnableDrawable(new BmsSkinComponentLookup(BmsSkinComponents.HitTarget, layoutVariant), _ => Empty())
            {
                RelativeSizeAxes = Axes.X,
                AutoSizeAxes = Axes.Y,
                Anchor = Anchor.BottomCentre,
                Origin = Anchor.Centre,
                CentreComponent = false,
            },
            columnLightLayer,
            MeasureLineArea = new BmsMeasureLineContainer
            {
                RelativeSizeAxes = Axes.Both,
            },
            ColumnArea,
            new SkinnableDrawable(new BmsSkinComponentLookup(BmsSkinComponents.StageForeground, layoutVariant))
            {
                RelativeSizeAxes = Axes.Both,
            },
            keyAreaOverNotesLayer,
            // Drawn last so hit explosions sit above the judgement line, bar lines and stage foreground.
            hitExplosionLayer,
        ];

        for (var i = 0; i < playfield.TotalColumns; i++)
        {
            Columns[i] = new BmsColumn(i, playfield);
            columnBackgrounds[i] = new SkinnableDrawable(new BmsSkinComponentLookup(BmsSkinComponents.ColumnBackground, layoutVariant, i))
            {
                RelativeSizeAxes = Axes.Y,
                CentreComponent = false,
            };
            columnLights[i] = new SkinnableDrawable(new BmsSkinComponentLookup(BmsSkinComponents.ColumnLight, layoutVariant, i), _ => Empty())
            {
                RelativeSizeAxes = Axes.Y,
                CentreComponent = false,
            };
        }

        addColumnsInVisualOrder(columnBackgroundLayer, column => columnBackgrounds[column.ColumnIndex]);
        addColumnsInVisualOrder(columnLightLayer, column => columnLights[column.ColumnIndex]);
        addColumnsInVisualOrder(columnFlow, column => (Drawable)column);
        addColumnsInVisualOrder(keyAreaOverNotesLayer, column => column.KeyArea);

        // Reparent each column's explosion container into the stage-level flow (in the same visual
        // order as the columns above) so it renders above the judgement line. The flow mirrors
        // columnFlow; width/margin are synced in Update() so each area overlays its column.
        addColumnsInVisualOrder(hitExplosionLayer, column => column.HitExplosionArea);
    }

    #region Disposal

    protected override void Dispose(bool isDisposing)
    {
        base.Dispose(isDisposing);

        if (skin.IsNotNull())
            skin.SourceChanged -= updateFromSkin;
    }

    #endregion

    protected override void Update()
    {
        base.Update();

        // Column draw positions are only valid after layout, and the playfield rescales
        // the stage every frame. Recompute the centring here so the non-scratch columns
        // stay centred regardless of layout timing or current scale (important for the
        // Hide Scratch mod, where computing this once during skin load left the columns
        // off-centre by half a column width).
        updateStageCentre();
        positionKeyAreas();
        positionColumnLayers();
        positionHitExplosionAreas();
    }

    protected override void UpdateAfterAutoSize()
    {
        base.UpdateAfterAutoSize();
        hasCompletedAutoSize = true;
    }

    private void positionColumnLayers()
    {
        for (var i = 0; i < Columns.Length; i++)
        {
            var column = (Drawable)Columns[i];
            positionColumnLayer(columnBackgrounds[i], column, ref columnBackgroundStates[i]);
            positionColumnLayer(columnLights[i], column, ref columnLightStates[i]);
        }
    }

    private static void positionColumnLayer(Drawable layer, Drawable column, ref ColumnLayoutState state)
    {
        var width = column.DrawWidth;
        if (!state.Valid || state.Width != width)
        {
            state.Width = width;
            layer.Width = width;
        }

        var margin = column.Margin;
        if (!state.Valid || !state.Margin.Equals(margin))
        {
            state.Margin = margin;
            layer.Margin = margin;
        }

        var alpha = column.Alpha;
        if (!state.Valid || state.Alpha != alpha)
        {
            state.Alpha = alpha;
            layer.Alpha = alpha;
        }

        state.Valid = true;
    }

    private void positionKeyAreas()
    {
        for (var i = 0; i < Columns.Length; i++)
        {
            var col = (Drawable)Columns[i];
            var area = Columns[i].KeyArea;
            var margin = area.Parent == Columns[i].KeyAreaUnderNotesLayer ? new MarginPadding() : col.Margin;
            positionKeyArea(area, col.DrawWidth, margin, col.Alpha, ref keyAreaStates[i]);
        }
    }

    private static void positionKeyArea(Drawable area, float width, MarginPadding margin, float alpha, ref ColumnLayoutState state)
    {
        if (!state.Valid || state.Width != width)
        {
            state.Width = width;
            area.Width = width;
        }

        if (!state.Valid || !state.Margin.Equals(margin))
        {
            state.Margin = margin;
            area.Margin = margin;
        }

        if (!state.Valid || state.Alpha != alpha)
        {
            state.Alpha = alpha;
            area.Alpha = alpha;
        }

        state.Valid = true;
    }

    private void positionHitExplosionAreas()
    {
        // The explosion areas live in a stage-level FillFlow mirroring columnFlow, so keeping each
        // area's width and margin equal to its column's is enough for the flow to lay them out
        // exactly over the columns — including layout changes, Hide Scratch, and 2P reordering.
        for (var i = 0; i < Columns.Length; i++)
        {
            positionColumnLayer(Columns[i].HitExplosionArea, (Drawable)Columns[i], ref hitExplosionAreaStates[i]);
        }
    }

    [BackgroundDependencyLoader]
    private void load()
    {
        skin.SourceChanged += updateFromSkin;
        updateFromSkin();
    }

    private void updateFromSkin()
    {
        // Until the next layout pass, DrawWidth can still reflect overlapping or previously sized columns.
        hasCompletedAutoSize = false;

        SkinHitTargetPosition = skin.GetConfig<BmsSkinConfigurationLookup, float>(new BmsSkinConfigurationLookup(LegacyManiaSkinConfigurationLookups.HitPosition))?.Value
                                ?? HIT_TARGET_POSITION;
        SkinLightPosition = skin.GetConfig<BmsSkinConfigurationLookup, float>(new BmsSkinConfigurationLookup(LegacyManiaSkinConfigurationLookups.LightPosition))?.Value
                            ?? 0;
        applyHitTargetPosition(true);
        barLineHeight.Value = skin.GetConfig<BmsSkinConfigurationLookup, float>(new BmsSkinConfigurationLookup(LegacyManiaSkinConfigurationLookups.BarLineHeight))?.Value
                              ?? DEFAULT_BAR_LINE_HEIGHT;
        barLineColour.Value = skin.GetConfig<BmsSkinConfigurationLookup, Color4>(new BmsSkinConfigurationLookup(LegacyManiaSkinConfigurationLookups.BarLineColour))?.Value
                              ?? DEFAULT_BAR_LINE_COLOUR;

        var stageStyle = (skin as BmsEmbeddedSkinSource)?.StageSkin?.Style;
        MeasureLineArea.Alpha = stageStyle?.ShowMeasureLines == false ? 0 : 1;
        hitTarget.Scale = new Vector2(1, stageStyle?.HitTargetHeightScale ?? 1);

        updateKeyAreaLayer(skin.GetConfig<BmsSkinConfigurationLookup, bool>(new BmsSkinConfigurationLookup(LegacyManiaSkinConfigurationLookups.KeysUnderNotes))?.Value ?? false);

        Padding = new MarginPadding
        {
            Top = skin.GetConfig<BmsSkinConfigurationLookup, float>(new BmsSkinConfigurationLookup(LegacyManiaSkinConfigurationLookups.StagePaddingTop))?.Value ?? 0,
            Bottom = skin.GetConfig<BmsSkinConfigurationLookup, float>(new BmsSkinConfigurationLookup(LegacyManiaSkinConfigurationLookups.StagePaddingBottom))?.Value ?? 0,
        };

        updateStageCentre();
    }

    internal void SetHitTargetPositionOffset(float offset)
    {
        if (HitTargetPositionOffset == offset)
            return;

        HitTargetPositionOffset = offset;
        applyHitTargetPosition();
    }

    internal void SetLightPositionOffset(float offset)
    {
        if (LightPositionOffset == offset)
            return;

        LightPositionOffset = offset;
        LightPositionOffsetChanged?.Invoke(offset);
    }

    internal void SetNoteHeightScale(float scale)
    {
        if (float.IsFinite(scale) && scale > 0)
            NoteHeightScale = scale;
    }

    private void applyHitTargetPosition(bool notifySkinPositionChanged = false)
    {
        var position = Math.Max(0, SkinHitTargetPosition + HitTargetPositionOffset);
        var changed = hitTargetPosition.Value != position;

        hitTargetPosition.Value = position;
        hitTarget.Y = -position;

        if (changed && notifySkinPositionChanged)
            SkinHitTargetPositionChanged?.Invoke(SkinHitTargetPosition);
    }

    private void updateKeyAreaLayer(bool keysUnderNotes)
    {
        keyAreaOverNotesLayer.Clear(false);

        foreach (var column in Columns)
            column.KeyAreaUnderNotesLayer.Clear(false);

        if (keysUnderNotes)
        {
            foreach (var column in Columns)
                column.KeyAreaUnderNotesLayer.Add(column.KeyArea);
        }
        else
            addColumnsInVisualOrder(keyAreaOverNotesLayer, column => column.KeyArea);
    }

    private void addColumnsInVisualOrder(FillFlowContainer target, Func<IBmsColumn, Drawable> selector)
    {
        for (var i = 0; i < Columns.Length; i++)
            target.Add(selector(Columns[BmsStageColumnLayout.ColumnAtVisualIndex(layoutVariant, i, Columns.Length)]));
    }

    private void updateStageCentre()
    {
        if (HasHudTransform)
        {
            if (Position != PositionOffset)
                Position = PositionOffset;
            return;
        }

        var nonScratchCentre = getNonScratchCentreX();
        var x = (DrawWidth / 2 - nonScratchCentre) * Scale.X;
        if (X != x)
            X = x;
        if (Y != 0)
            Y = 0;
    }

    private struct ColumnLayoutState
    {
        internal float Width;
        internal MarginPadding Margin;
        internal float Alpha;
        internal bool Valid;
    }

    private float getNonScratchCentreX()
    {
        var min = float.MaxValue;
        var max = float.MinValue;

        foreach (var column in Columns)
        {
            if (BmsLayout.IsScratchColumn(column.ColumnIndex, layoutVariant))
                continue;

            var d = (Drawable)column;
            min = Math.Min(min, d.DrawPosition.X);
            max = Math.Max(max, d.DrawPosition.X + d.DrawWidth);
        }

        return min == float.MaxValue ? DrawWidth / 2 : (min + max) / 2;
    }
}
