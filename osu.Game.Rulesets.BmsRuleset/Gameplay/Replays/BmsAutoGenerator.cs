using System;
using System.Collections.Generic;
using System.Linq;
using RhythmEngine.Core;
using osu.Game.Rulesets.BmsRuleset.Beatmaps;
using osu.Game.Rulesets.BmsRuleset.Beatmaps.Objects;
using osu.Game.Rulesets.BmsRuleset.BmsParser;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Configuration;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement.Profiles;
using osu.Game.Rulesets.BmsRuleset.IO.Input;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Replays;

namespace osu.Game.Rulesets.BmsRuleset.Gameplay.Replays;

public class BmsAutoGenerator : AutoGenerator<BmsReplayFrame>
{
    private readonly BmsEngineChart compiled;
    private readonly bool scratchOnly;

    public BmsAutoGenerator(BmsBeatmap beatmap, IReadOnlyList<Mod>? mods = null, bool scratchOnly = false)
        : this(beatmap, new BmsEngineChart(beatmap, GameplayProfile.FromMods(mods ?? [])), scratchOnly)
    {
    }

    internal BmsAutoGenerator(BmsBeatmap beatmap, BmsEngineChart compiled, bool scratchOnly = false)
        : base(beatmap)
    {
        this.compiled = compiled;
        this.scratchOnly = scratchOnly;
    }

    internal readonly record struct ActionPoint(double Time, BmsAction Action, bool Press);

    protected override void GenerateFrames()
    {
        var active = new List<BmsAction>();

        foreach (var point in GenerateActionPoints())
        {
            if (point.Press)
            {
                if (active.Contains(point.Action))
                    continue;

                active.Add(point.Action);
            }
            else if (!active.Remove(point.Action))
                continue;

            Frames.Add(new BmsReplayFrame(point.Time, active.ToArray()));
        }
    }

    internal IEnumerable<ActionPoint> GenerateActionPoints()
    {
        var beatmap = (BmsBeatmap)Beatmap;
        var source = beatmap.HitObjects.Where(compiled.Ids.ContainsKey)
            .Select(note => new AutoplayNoteTime(compiled.Ids[note], note.StartTime, note is BmsLongNote hold ? hold.EndTime : note.StartTime));
        var plan = compiled.Configuration.Autoplay ?? throw new NotSupportedException($"{compiled.Configuration.ProfileId} does not support autoplay.");
        foreach (var input in plan(compiled.Chart, source))
        {
            var action = BmsKeyBindingConfiguration.ActionForColumn(beatmap.LayoutVariant, input.Lane);
            if (input.Control == 1 && action is { } primary)
                action = BmsKeyBindingConfiguration.ReverseScratchAction(primary);
            if (action is { } mapped && (!scratchOnly || BmsLayout.IsScratchColumn(input.Lane, beatmap.LayoutVariant)))
                yield return new ActionPoint(input.Time, mapped, input.Pressed);
        }
    }
}
