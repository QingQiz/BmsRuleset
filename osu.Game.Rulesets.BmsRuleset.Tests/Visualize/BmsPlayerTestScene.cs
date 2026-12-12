using System.Collections.Generic;
#nullable enable
using System.Linq;
using System.Runtime.CompilerServices;
using System;
using osu.Framework.Allocation;
using osu.Framework.Audio;
using osu.Framework.Graphics.Rendering;
using osu.Framework.Graphics.Textures;
using osu.Framework.IO.Stores;
using osu.Framework.Platform;
using osu.Game.Beatmaps;
using osu.Game.Database;
using osu.Game.IO;
using osu.Game.Rulesets.BmsRuleset.Beatmaps;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Configuration;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Replays;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Scoring;
using osu.Game.Rulesets.BmsRuleset.UI.Gameplay.Components;
using osu.Game.Rulesets.BmsRuleset.UI.Gameplay;
using osu.Game.Rulesets.Judgements;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Replays;
using osu.Game.Screens.Play;
using osu.Game.Tests.Visual;

namespace osu.Game.Rulesets.BmsRuleset.Tests.Visualize;

/// <summary>
/// Shared base for BMS visual player scenes. Centralises the boilerplate
/// <see cref="IStorageResourceProvider"/> implementation, the resolved
/// <see cref="GameHost"/>, and common player/playfield accessors.
/// </summary>
public abstract partial class BmsPlayerTestScene : PlayerTestScene, IStorageResourceProvider
{
    protected override bool HasCustomSteps => true;

    protected override double TimePerAction => 0;

    /// <summary>
    /// The currently-loaded <see cref="BmsPlayfield"/>. Must be called after the player is loaded.
    /// </summary>
    protected BmsPlayfield Playfield => (BmsPlayfield)Player.DrawableRuleset.Playfield;

    // Explicit replay seeks publish the completed state without historical result callbacks.
    protected IReadOnlyList<JudgementResult> CurrentResults => Playfield.Stage.Columns
        .SelectMany(column => column.HitObjectContainer.Entries)
        .OfType<BmsHitObjectLifetimeEntry>()
        .Select(entry => entry.ReplayResult)
        .Where(result => result?.HasResult == true)
        .OrderBy(result => result!.TimeAbsolute)
        .Cast<JudgementResult>().ToArray();

    // Presentation tests need ordinary replay frames rather than silent explicit jumps.
    protected void SeekReplayInFrames(double time, bool pauseGameplay = true)
    {
        if (pauseGameplay)
            Player.GameplayClockContainer.Stop();
        Player.DrawableRuleset.UpdateSubTree();
        var updates = 0;

        do
        {
            var target = Math.Min(time, Player.DrawableRuleset.FrameStableClock.CurrentTime + 16);
            if (target < Player.DrawableRuleset.FrameStableClock.CurrentTime)
                Player.GameplayClockContainer.Seek(target);
            else
                AdvanceReplayClock(target);
            Player.DrawableRuleset.UpdateSubTree();
            if (++updates > 100000)
                throw new InvalidOperationException("Replay did not reach the requested time.");
        } while (Math.Abs(Player.DrawableRuleset.FrameStableClock.CurrentTime - time) > .001);
    }

    protected void AdvanceReplayClock(double time) => gameplayClock(Player.GameplayClockContainer).Seek(time);

    // Advancing the underlying test clock preserves ordinary playback without raising an explicit seek.
    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "GameplayClock")]
    private static extern ref FramedBeatmapClock gameplayClock(GameplayClockContainer container);

    // Fixed-plan execution scenes supply numerical contexts; input-generation scenes use actual input events.
    protected private void PressColumn(BmsColumn column, double inputTime, bool reverseScratch = false)
    {
        var frame = frameFor(column);
        column.Judgements.QueueInput(inputTime, column.Index, true, reverseScratch);
        column.Judgements.ProcessFrame(frame with { SimulationTime = Math.Max(inputTime, frame.SimulationTime) }, 0, Playfield.JudgementAlgorithm);
    }

    protected private void ReleaseColumn(BmsColumn column, double inputTime, bool reverseScratch = false)
    {
        var frame = frameFor(column);
        column.Judgements.QueueInput(inputTime, column.Index, false, reverseScratch);
        column.Judgements.ProcessFrame(frame with { SimulationTime = Math.Max(inputTime, frame.SimulationTime) }, 0, Playfield.JudgementAlgorithm);
    }

    private static BmsFrameContext frameFor(BmsColumn column)
        => new(column.Time.Current, (column.Clock as IGameplayClock)?.GetTrueGameplayRate() ?? column.Clock.Rate,
            (column.Clock as IGameplayClock)?.IsRewinding == true || column.Time.Elapsed < 0);

    [Resolved]
    protected GameHost Host { get; private set; } = null!;

    protected override Ruleset CreatePlayerRuleset() => new BmsRuleset();

    // Timeline assertions exercise the result simulation; live gameplay only exposes current gauge states.
    private protected IReadOnlyList<GameplayHealthHistoryEvent> SimulateGaugeHistory()
    {
        var replay = Player.DrawableRuleset.ReplayScore?.Replay ?? Player.Score.Replay;
        return BmsReplaySimulation.Run(Playfield.Beatmap, replay, Player.Score.ScoreInfo).Gauges
            .Where(entry => entry.Time <= Player.DrawableRuleset.FrameStableClock.CurrentTime).ToArray();
    }

    /// <summary>
    /// Creates a <see cref="BmsTestSkins.SkinnedTestPlayer"/> backed by the requested skin.
    /// Pass <c>null</c> for <paramref name="createReplay"/> to disable replay entirely
    /// (notes scroll, manual input still possible).
    /// </summary>
    protected BmsTestSkins.SkinnedTestPlayer CreateBmsPlayer(
        Func<BmsBeatmap, IList<ReplayFrame>>? createReplay,
        BmsTestSkins.SkinKind skin = BmsTestSkins.SkinKind.Argon,
        BmsJudgementAlgorithm? replayAlgorithm = null,
        IReadOnlyList<Mod>? replayMods = null)
        => new(BmsTestSkins.CreateSkinSource(skin, this), createReplay, replayAlgorithm, replayMods);

    #region IStorageResourceProvider

    IRenderer IStorageResourceProvider.Renderer => Host.Renderer;

    AudioManager IStorageResourceProvider.AudioManager => Audio;

    IResourceStore<byte[]> IStorageResourceProvider.Files => null!;

    IResourceStore<byte[]> IStorageResourceProvider.Resources => base.Resources;

    RealmAccess IStorageResourceProvider.RealmAccess => null!;

    IResourceStore<TextureUpload> IStorageResourceProvider.CreateTextureLoaderStore(IResourceStore<byte[]> underlyingStore) =>
        Host.CreateTextureLoaderStore(underlyingStore);

    #endregion

}
