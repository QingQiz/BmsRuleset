using System;
using System.Collections.Generic;
using System.Numerics;
using osu.Framework.Allocation;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Localisation;
using osu.Game.Rulesets.BmsRuleset.Beatmaps;
using osu.Game.Rulesets.BmsRuleset.Beatmaps.Objects;
using osu.Game.Rulesets.BmsRuleset.BmsParser;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Configuration;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Replays;
using osu.Game.Rulesets.BmsRuleset.IO.Input;
using osu.Game.Rulesets.BmsRuleset.Localisation;
using osu.Game.Rulesets.BmsRuleset.UI.Gameplay;
using osu.Game.Rulesets.BmsRuleset.UI.Icons;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.UI;

namespace osu.Game.Rulesets.BmsRuleset.Gameplay.Mods;

public partial class BmsModAutoScratch : Mod, IApplicableToDrawableRuleset<BmsHitObject>, IApplicableToScoreSelection, IBmsActionProducer
{
    /// <summary>Actions controlled by this layout's scratch lanes, in bit order for the generated frames.</summary>
    private readonly List<BmsAction> scratchActions = [];
    private (double Time, uint Actions)[] frames = [];
    private int nextFrame;
    private uint pressedActions;
    private Action<BmsAction> press = null!;
    private Action<BmsAction> release = null!;
    private double lastTime = double.NegativeInfinity;
    private BmsInputManager input = null!;

    void IBmsActionProducer.UpdateActions(double time)
    {
        // Playback already contains the generated actions at their actual delivery times.
        if (input.ReplayInputHandler == null)
            UpdateActions(time);
    }

    bool IBmsActionProducer.AllowPhysicalAction(BmsAction action) => !scratchActions.Contains(action);

    public override string Name => BmsStrings.ModAutoScratchName.ToString();

    public override string Acronym => BmsStrings.ModAutoScratchAcronym.ToString();

    public override IconUsage? Icon => BmsIcons.AutoScratch;

    public override LocalisableString Description => BmsStrings.ModAutoScratch;

    public override ModType Type => ModType.Automation;

    public IScoreSelectionRule ScoreSelectionRule => BmsModTypeScoreSelectionRule<BmsModAutoScratch>.REDUCTION;

    public void ApplyToDrawableRuleset(DrawableRuleset<BmsHitObject> drawableRuleset)
    {
        var playfield = (BmsPlayfield)drawableRuleset.Playfield;
        input = (BmsInputManager)((BmsDrawableRuleset)drawableRuleset).KeyBindingInputManager;
        PrepareActions(playfield.Beatmap, drawableRuleset.Dependencies.Get<BmsEngineChart>(),
            action => input.KeyBindingContainer.TriggerPressed(action), input.KeyBindingContainer.TriggerReleased);
    }

    internal void PrepareActions(BmsBeatmap beatmap, BmsEngineChart compiled, Action<BmsAction> onPress, Action<BmsAction> onRelease)
    {
        press = onPress;
        release = onRelease;

        // 24K pitch bends use ordinary keyboard actions that remain playable in generic layouts.
        scratchActions.Clear();
        for (var column = 0; column < beatmap.TotalColumns; column++)
        {
            if (!BmsLayout.IsScratchColumn(column, compiled.Layout))
                continue;

            var primary = BmsKeyBindingConfiguration.ActionForColumn(compiled.Layout, column)!.Value;
            scratchActions.Add(primary);
            if (BmsKeyBindingConfiguration.ReverseScratchAction(primary) is { } reverse)
                scratchActions.Add(reverse);
        }

        var schedule = new List<(double Time, uint Actions)>();
        var actions = 0u;
        foreach (var point in new BmsAutoGenerator(beatmap, compiled).GenerateActionPoints())
        {
            var index = scratchActions.IndexOf(point.Action);
            if (index < 0)
                continue;

            var direction = 1u << index;
            actions = point.Press ? actions | direction : actions & ~direction;
            // Adjacent holds need a release and a new press even at the same timestamp.
            schedule.Add((point.Time, actions));
        }

        frames = schedule.ToArray();
        nextFrame = 0;
        pressedActions = 0;
        lastTime = double.NegativeInfinity;
    }

    internal void UpdateActions(double time)
    {
        if (time < lastTime)
        {
            // A seek restores held inputs without replaying every intervening tap.
            var low = 0;
            var high = frames.Length;
            while (low < high)
            {
                var middle = low + (high - low) / 2;
                if (frames[middle].Time <= time) low = middle + 1;
                else high = middle;
            }

            nextFrame = low;
            applyActions(low == 0 ? 0 : frames[low - 1].Actions);
        }

        lastTime = time;
        while (nextFrame < frames.Length && frames[nextFrame].Time <= time)
            applyActions(frames[nextFrame++].Actions);
    }

    private void applyActions(uint targetActions)
    {
        // Release before pressing so tail reversals follow the framework's ordinary input order.
        while (pressedActions != targetActions)
        {
            var released = pressedActions & ~targetActions;
            var index = BitOperations.TrailingZeroCount(released != 0 ? released : targetActions & ~pressedActions);
            pressedActions ^= 1u << index;
            if (released != 0) release(scratchActions[index]);
            else press(scratchActions[index]);
        }
    }
}
