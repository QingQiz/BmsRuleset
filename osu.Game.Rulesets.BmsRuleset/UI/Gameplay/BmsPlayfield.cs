using System.Linq;
using System;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics.Primitives;
using osu.Framework.Graphics;
using osu.Framework.Input.Bindings;
using osu.Framework.Input.Events;
using osu.Framework.Platform;
using osu.Game.Rulesets.BmsRuleset.Beatmaps.Objects;
using osu.Game.Rulesets.BmsRuleset.Beatmaps;
using osu.Game.Rulesets.BmsRuleset.BmsParser;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Configuration;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement.Framework;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement.Profiles;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Scoring;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Replays;
using osu.Game.Rulesets.BmsRuleset.IO.Input;
using osu.Game.Rulesets.BmsRuleset.UI.Gameplay.Components;
using osu.Game.Rulesets.BmsRuleset.UI.Gameplay.Drawables.Objects;
using osu.Game.Rulesets.BmsRuleset.UI.Gameplay.Drawables;
using osu.Game.Rulesets.BmsRuleset.UI.Gameplay.Judgement;
using osu.Game.Rulesets.BmsRuleset.UI.Skinning.Configuration;
using osu.Game.Rulesets.BmsRuleset.UI.Skinning.Embedded;
using osu.Game.Rulesets.BmsRuleset.UI.Skinning.Runtime;
using osu.Game.Rulesets.Objects.Drawables;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Scoring;
using osu.Game.Rulesets.UI;
using osu.Game.Screens.Play;
using osu.Game.Skinning;
using osuTK;
using JudgementResult = osu.Game.Rulesets.Judgements.JudgementResult;

namespace osu.Game.Rulesets.BmsRuleset.UI.Gameplay;

/// <inheritdoc cref="Playfield" />
/// <summary>
///     Native BMS playfield.  Manages the stage, hit-object container, key-sound playback,
///     judgement display, scroll-speed HUD, and input routing for all BMS layout variants.
/// </summary>
[Cached]
public sealed partial class BmsPlayfield : Playfield, IKeyBindingHandler<BmsAction>
{
    #region Constants

    private const float minimum_side_padding = 20;

    #endregion

    #region Construction

    private readonly Func<BmsEngineChart> getEngineChart;

    internal BmsEngineChart EngineChart => getEngineChart();

    internal BmsPlayfield(BmsBeatmap beatmap, Func<BmsEngineChart> getEngineChart)
    {
        Beatmap = beatmap;
        this.getEngineChart = getEngineChart;
        textEventController = new BmsGameplayTextEventController(beatmap.TextEvents);

        activeSkin = new BmsEmbeddedSkinSource();
        skinCache = new BmsGameplaySkinCache(activeSkin);

        TotalColumns = Math.Max(1, beatmap.TotalColumns);
        InitialPoolSizes = BmsHitObjectPoolPlan.Create(beatmap.HitObjects, TotalColumns);
        InitialHitExplosionSizes = BmsHitObjectPoolPlan.CreateHitExplosionSizes(beatmap.HitObjects, TotalColumns);
        InitialLongNoteHitExplosionSizes = BmsHitObjectPoolPlan.CreateLongNoteHitExplosionSizes(beatmap.HitObjects, TotalColumns);
        LayoutVariant = beatmap.LayoutVariant;
        TimingMap = beatmap.TimingMap;
        ScrollController = new BmsGameplayScrollController(TimingMap);
        ScrollController.InitializeVisibility(beatmap);
        ScrollController.ScrollSpeedChanged += onScrollSpeedChanged;

        Anchor = Anchor.Centre;
        Origin = Anchor.Centre;
        RelativeSizeAxes = Axes.Both;

        Stage = new BmsStage(this);
        Stage.SkinHitTargetPositionChanged += onSkinHitTargetPositionChanged;
        foreach (var column in Stage.Columns.Cast<BmsColumn>())
            column.JudgementBridge = new BmsJudgementBridge(this, column);

        InternalChildren =
        [
            Stage,
        ];
    }

    private void initialiseJudgementEngine()
    {
        var judgementColumns = Stage.Columns.Cast<BmsColumn>().ToArray();
        judgementEngine = new BmsJudgementEngine(EngineChart, judgementColumns.Select(column =>
            new BmsJudgementColumnDefinition(column.Index, column.JudgementBridge)).ToArray(), chart =>
            healthProcessor?.CreateEngineHealth(chart) ?? chart.Configuration.Health, session =>
        {
            scoreProcessor?.ApplyEngineState(session);
            healthProcessor?.ApplyEngineState(session);
        });

        foreach (var column in judgementColumns)
        {
            column.Judgements = judgementEngine.GetColumn(column.Index);
            var container = (BmsColumnHitObjectContainer)column.HitObjectContainer;
            container.Judgements = column.Judgements;
            container.JudgementBridge = column.JudgementBridge;
        }
    }

    #endregion

    #region Disposal

    protected override void Dispose(bool isDisposing)
    {
        ScrollController.ScrollSpeedChanged -= onScrollSpeedChanged;
        Stage.SkinHitTargetPositionChanged -= onSkinHitTargetPositionChanged;
        NewResult -= onNewResult;
        parentSkin.SourceChanged -= updateEmbeddedSkinFallback;
        base.Dispose(isDisposing);
        skinCache.Dispose();
        activeSkin.Dispose();
    }

    #endregion

    #region HitObject routing

    public override void Add(HitObject hitObject)
    {
        if (hitObject is BmsHitObject bmsHo)
        {
            var col = bmsHo.Column;

            if (col >= 0 && col < Stage.Columns.Length)
            {
                ((Playfield)Stage.Columns[col]).Add(hitObject);
                return;
            }
        }

        base.Add(hitObject);
    }

    #endregion

    #region Skin

    internal void RefreshStageSkin() => activeSkin.Refresh();

    private void updateEmbeddedSkinFallback()
    {
        activeSkin.SetSources(parentSkin, BmsEmbeddedSkinFallbackFactory.Create(parentSkin.AllSources, Beatmap, host.Renderer));
    }

    #endregion

    #region BmsEvents

    private readonly BmsGameplayTextEventController textEventController;

    private void triggerEvents()
    {
        textEventController.Update(Time.Current, gameplayEvents.RaiseText);
    }

    #endregion

    #region Public properties

    public int TotalColumns { get; }

    internal BmsHitObjectPoolPlan.ColumnSizes[] InitialPoolSizes { get; }

    internal int[] InitialHitExplosionSizes { get; }

    internal int[] InitialLongNoteHitExplosionSizes { get; }

    public BmsLayoutVariant LayoutVariant { get; }

    public BmsStage Stage { get; }

    public override Quad SkinnableComponentScreenSpaceDrawQuad => Stage.ScreenSpaceDrawQuad;

    internal void AddBehindStage(Drawable drawable) => AddInternal(drawable);

    public BmsTimingMap? TimingMap { get; }

    internal BmsGameplayScrollController ScrollController { get; }

    /// <summary>
    /// Applied only to predictable scrolling visuals so judgements remain based on <c>Time.Current</c>.
    /// </summary>
    internal BindableDouble VisualOffset { get; } = new();

    internal BindableDouble LongNoteTailVisualOffset { get; } = new();

    // Null identifies replays recorded before selectable algorithms were introduced.
    internal BmsJudgementAlgorithm? JudgementAlgorithm { get; set; } = BmsJudgementAlgorithm.Combo;

    #endregion

    #region Skin / DI

    [Cached(typeof(ISkinSource))]
    private readonly BmsEmbeddedSkinSource activeSkin;

    internal BmsEmbeddedSkinSource GameplaySkin => activeSkin;

    [Cached]
    private readonly BmsGameplaySkinCache skinCache;

    internal readonly BmsBeatmap Beatmap;

    private BmsHealthProcessor? healthProcessor => resolvedHealthProcessor as BmsHealthProcessor;

    private BmsScoreProcessor? scoreProcessor => resolvedScoreProcessor as BmsScoreProcessor;

    [Resolved(CanBeNull = true)]
    private HealthProcessor? resolvedHealthProcessor { get; set; }

    [Resolved(CanBeNull = true)]
    private ScoreProcessor? resolvedScoreProcessor { get; set; }

    [Resolved]
    private GameHost host { get; set; } = null!;

    [Resolved]
    private ISkinSource parentSkin { get; set; } = null!;

    [Resolved]
    private DrawableRuleset drawableRuleset { get; set; } = null!;

    [Resolved]
    private IBmsGameplayEvents gameplayEvents { get; set; } = null!;

    private BmsJudgementEngine judgementEngine = null!;

    #endregion

    #region Input

    public bool OnPressed(KeyBindingPressEvent<BmsAction> e)
    {
        if (restoringReplayInput) return true;

        switch (e.Action)
        {
            case BmsAction.IncreaseScrollSpeed:
                ScrollController.AdjustScrollSpeed(1);
                return true;

            case BmsAction.DecreaseScrollSpeed:
                ScrollController.AdjustScrollSpeed(-1);
                return true;
        }

        var column = BmsKeyBindingConfiguration.ActionToColumn(e.Action, LayoutVariant);

        if (column == null || column.Value >= TotalColumns)
            return false;

        judgementEngine.QueueInput(Time.Current, column.Value, true, BmsKeyBindingConfiguration.IsReverseScratch(e.Action));
        return true;
    }

    public void OnReleased(KeyBindingReleaseEvent<BmsAction> e)
    {
        if (restoringReplayInput) return;

        switch (e.Action)
        {
            case BmsAction.IncreaseScrollSpeed:
            case BmsAction.DecreaseScrollSpeed:
                return;
        }

        var column = BmsKeyBindingConfiguration.ActionToColumn(e.Action, LayoutVariant);

        if (column == null || column.Value >= TotalColumns)
            return;

        judgementEngine.QueueInput(Time.Current, column.Value, false, BmsKeyBindingConfiguration.IsReverseScratch(e.Action));
    }

    private void processJudgementFrame()
    {
        if (replayVisualsPending && isReplaySeekFrame)
        {
            replayVisualsPending = false;
            foreach (var column in Stage.Columns.Cast<BmsColumn>())
                column.JudgementBridge.SynchroniseReplayVisuals();
            gameplayEvents.RaiseReplaySeeked();
        }

        if (Clock is IHasReplayHandler { ReplayInputHandler: BmsFramedReplayInputHandler { IsJudgementFrame: false } })
            return;

        judgementEngine.ProcessFrame(new BmsFrameContext(Time.Current, (Clock as IGameplayClock)?.GetTrueGameplayRate() ?? Clock.Rate,
            (Clock as IGameplayClock)?.IsRewinding == true), Time.Elapsed, JudgementAlgorithm);
    }

    internal void CompleteAtEnd(double time)
    {
        processJudgementFrame();
        judgementEngine.CompleteLongNotesAtEnd(new BmsFrameContext(time,
            (Clock as IGameplayClock)?.GetTrueGameplayRate() ?? Clock.Rate));
    }

    #endregion

    #region Scroll Speed

    public double ScrollSpeed => ScrollController.ScrollSpeed;

    private void onScrollSpeedChanged(double multiplier)
    {
        gameplayEvents.RaiseScrollSpeedChanged(multiplier);
        // The framework's default lifetime starts at hit time; BMS scroll needs notes alive
        // before then so near-future objects can be positioned and judged.
        RefreshAllLifetimes();
    }

    private void onSkinHitTargetPositionChanged(float position)
    {
        ScrollController.SetHitTargetPosition(position);

        if (IsLoaded)
            RefreshAllLifetimes();
    }

    internal void RefreshAllLifetimes()
    {
        var currentTime = IsLoaded ? Time.Current : (double?)null;

        foreach (var column in Stage.Columns)
        {
            if (column.HitObjectContainer is BmsColumnHitObjectContainer container)
                container.RefreshAllEntries(currentTime);
        }
    }

    internal void ApplyVisualOffsetToAllLifetimes()
    {
        foreach (var column in Stage.Columns)
        {
            if (column.HitObjectContainer is BmsColumnHitObjectContainer container)
                container.ApplyVisualOffsetToAllEntries();
        }
    }

    internal void ApplyLongNoteTailVisualOffsetToAllHitObjects()
    {
        foreach (var longNote in Beatmap.HitObjects.OfType<BmsLongNote>())
            ScrollController.ApplyLongNoteTailVisualOffset(longNote, LongNoteTailVisualOffset.Value);
    }

    #endregion

    #region Lifecycle

    internal bool HasPendingVisualUpdate { get; private set; }

    internal void BeginGameplayFrame()
    {
        // Parent input is forwarded before FrameStabilityContainer advances our clock.
        // Flush that complete batch here so its original judgement time is preserved;
        // local devices and replay inputs are flushed later in UpdateSubTree.
        if (IsLoaded && judgementEngine.HasPendingInputs)
            processJudgementFrame();

        skinCache.RefreshIdleSkins();
        HasPendingVisualUpdate = false;
        foreach (var column in Stage.Columns)
            ((BmsColumnHitObjectContainer)column.HitObjectContainer).BeginGameplayFrame();
    }

    internal void EndGameplayFrame()
    {
        foreach (var column in Stage.Columns)
            ((BmsColumnHitObjectContainer)column.HitObjectContainer).EndGameplayFrame(!HasPendingVisualUpdate);
        if (HasPendingVisualUpdate)
            base.UpdateSubTree();
        HasPendingVisualUpdate = false;
    }

    // Frame stability requests masking after every replay input. While visual traversal is
    // deferred, the final game-frame pass will mask the complete, current set of pulses.
    public override bool UpdateSubTreeMasking() => !HasPendingVisualUpdate && base.UpdateSubTreeMasking();

    public override bool UpdateSubTree()
    {
        if (IsLoaded)
            processJudgementFrame();

        var canDefer = IsLoaded;
        foreach (var column in Stage.Columns)
            canDefer &= ((BmsColumnHitObjectContainer)column.HitObjectContainer).CanDeferUpdate;

        if (canDefer)
        {
            updateScrollPosition();
            // Input is dispatched by our parent before this traversal. Holds still need passive
            // tails, HCN ticks and light pulses at every timestamp, without visiting future skins.
            foreach (var column in Stage.Columns)
                ((BmsColumnHitObjectContainer)column.HitObjectContainer).UpdateDeferredFrame();
            HasPendingVisualUpdate = true;
            return true;
        }

        HasPendingVisualUpdate = false;
        return base.UpdateSubTree();
    }

    internal double DisplayTime { get; private set; }

    internal static double ComputeDisplayTime(double currentTime, double visualOffset, double playbackRate) =>
        currentTime + visualOffset * playbackRate;

    [BackgroundDependencyLoader(true)]
    private void load()
    {
        activeSkin.StageSkin = new BmsStageSkin(() => drawableRuleset is BmsDrawableRuleset bmsRuleset
            ? bmsRuleset.StageHudController.GetStageStyle(LayoutVariant)
            : new BmsStageStyle());
        initialiseJudgementEngine();
        ScrollController.SetHitTargetPosition(Stage.SkinHitTargetPosition);

        parentSkin.SourceChanged += updateEmbeddedSkinFallback;
        updateEmbeddedSkinFallback();
        skinCache.WarmLongNoteTextures(Beatmap, host.Renderer);
    }

    protected override HitObjectLifetimeEntry CreateLifetimeEntry(HitObject hitObject)
        => hitObject is BmsHitObject note ? CreateNoteLifetimeEntry(note) : base.CreateLifetimeEntry(hitObject);

    internal BmsHitObjectLifetimeEntry CreateNoteLifetimeEntry(BmsHitObject note)
        => new(note, ScrollController, () => VisualOffset.Value, note is BmsInvisibleNote ? null : EngineChart.TimingFor(note));

    protected override void LoadComplete()
    {
        base.LoadComplete();

        populateMeasureLines();

        // Subscribe to per-column NewResult events so BmsPlayfield aggregates all results.
        foreach (var column in Stage.Columns)
        {
            if (column is Playfield pf)
            {
                pf.NewResult += onNewResult;
                AddNested(pf);
            }
        }

        VisualOffset.BindValueChanged(_ => ApplyVisualOffsetToAllLifetimes());
        LongNoteTailVisualOffset.BindValueChanged(_ => ApplyLongNoteTailVisualOffsetToAllHitObjects());
        ApplyLongNoteTailVisualOffsetToAllHitObjects();
        RefreshAllLifetimes();
    }

    protected override void Update()
    {
        updateScrollPosition();

        base.Update();

        triggerEvents();
    }

    protected override void UpdateAfterChildren()
    {
        base.UpdateAfterChildren();

        // The HUD controller measures the Stage after the playfield has updated its columns.
        updateStageScale();
    }

    private void updateScrollPosition()
    {
        DisplayTime = ComputeDisplayTime(Time.Current, VisualOffset.Value, ScrollController.PlaybackRate);
        ScrollController.Update(DisplayTime);
    }

    #endregion

    #region Layout

    private void populateMeasureLines()
    {
        if (TimingMap == null)
            return;

        Stage.MeasureLineArea.SetTimingMap(TimingMap, ScrollController, Stage);
    }

    private void updateStageScale()
    {
        if (Stage.HasHudTransform)
            return;

        if (!Stage.IsLoaded || Stage.DrawWidth <= 0 || DrawWidth <= 0)
            return;

        var healthReserve = Math.Max(64, minimum_side_padding);
        var availableWidth = Math.Max(1, DrawWidth - healthReserve * 2);
        var scale = Math.Min(1, availableWidth / Stage.FullLayoutWidth);

        if (float.IsFinite(scale) && scale > 0)
        {
            var stageScale = new Vector2(scale, 1);
            if (Stage.Scale != stageScale)
                Stage.Scale = stageScale;
        }
    }

    #endregion

    #region Judgements

    private void onNewResult(DrawableHitObject drawableHitObject, JudgementResult result)
    {
        if (result is BmsJudgementResult { SuppressPenalty: true })
            return;
        if (drawableHitObject is not DrawableBmsHitObject)
            return;

        requestJudgementDisplay(result.Type);
    }

    internal void RegisterNonConsumingJudgement(HitResult type, double expectedTime, int column, in BmsFrameContext frame)
    {
        scoreProcessor?.RegisterNonConsumingJudgement(type, frame.SimulationTime, expectedTime, column, frame.EngineResult!);
        ApplyEngineResult(frame.EngineResult!);
        requestJudgementDisplay(type);
    }

    internal void ApplyEngineResult(RhythmEngine.Core.JudgementResult result)
    {
        scoreProcessor?.ApplyEngineScore(result.Score);
        healthProcessor?.ApplyEngineTick(result);
    }

    private void requestJudgementDisplay(HitResult result)
    {
        if (IsRebuildingReplay) return;
        if (result is HitResult.IgnoreMiss or HitResult.IgnoreHit)
            return;

        if (judgementEngine.Profile.TimingKindFor(result) == ResultTimingKind.Untimed)
            textEventController.TriggerMistake(gameplayEvents.RaiseText);

        gameplayEvents.RaiseJudgementDisplayed(result);
    }

    /// <summary>
    ///     Registers a separate CN/HCN endpoint through the score and health processors.
    /// </summary>
    internal void ApplySyntheticLongNoteEndpoint(
        BmsLongNoteEndpointResult endpoint, bool suppressPenalty,
        RhythmEngine.Core.JudgementResult engineResult)
    {
        var note = endpoint.Source;
        var scoreResult = scoreProcessor?.ApplySyntheticLongNoteEndpoint(endpoint, suppressPenalty, engineResult);

        if (scoreResult != null) healthProcessor?.ApplyResult(scoreResult);

        if (!IsRebuildingReplay && endpoint.Kind == BmsLongNoteEndpointKind.Tail && endpoint.Result.IsHit())
        {
            var column = Math.Clamp(note.Column, 0, Stage.Columns.Length - 1);
            Stage.Columns[column].TriggerHitExplosion(BmsHitLightStyle.Hold);
        }

        if (!suppressPenalty)
            requestJudgementDisplay(endpoint.Result);
    }

    #endregion
}
