using System;
using System.Collections.Generic;
using System.Threading;
using osu.Game.Beatmaps;
using osu.Game.Rulesets.BmsRuleset.Beatmaps;
using osu.Game.Rulesets.BmsRuleset.Beatmaps.Objects;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement.Profiles;
using osu.Game.Rulesets.Difficulty;
using osu.Game.Rulesets.Difficulty.Preprocessing;
using osu.Game.Rulesets.Difficulty.Skills;
using osu.Game.Rulesets.Mods;
using osu.Game.Utils;

namespace osu.Game.Rulesets.BmsRuleset.Gameplay.Difficulty;

public class BmsDifficultyCalculator(IRulesetInfo ruleset, IWorkingBeatmap beatmap) : DifficultyCalculator(ruleset, beatmap)
{
    // Increment when model, conversion or mod changes affect calculated star ratings.
    public const int DIFFICULTY_VERSION = 2;

    public override int Version => DIFFICULTY_VERSION;

    internal CancellationToken CalculationCancellationToken { get; set; }

    /// <summary>Raw chain contributions keyed by playable objects, shared with progressive difficulty subsets.</summary>
    private Dictionary<BmsHitObject, int> chainContributions = [];

    /// <summary>Converts the selected subset's combined chain length to its displayed maximum.</summary>
    private Func<int, int> comboForChain = null!;

    /// <summary>Rating tolerance derived from the profile's GREAT window; zero on an empty chart.</summary>
    private double hitLeniency;

    protected override DifficultyAttributes CreateDifficultyAttributes(IBeatmap beatmap, Mod[] mods, Skill[] skills)
    {
        CalculationCancellationToken.ThrowIfCancellationRequested();
        var clockRate = ModUtils.CalculateRateWithMods(mods);
        // The base calculator retains the full playable chart when passing a progressive wrapper.
        var bmsBeatmap = (BmsBeatmap)Beatmap;

        var timings = new List<BmsNoteTiming>(beatmap.HitObjects.Count);
        var chain = 0;
        foreach (var hitObject in beatmap.HitObjects)
        {
            if (hitObject is not BmsHitObject note || !chainContributions.TryGetValue(note, out var contribution))
                continue;

            chain += contribution;
            timings.Add(new BmsNoteTiming(note.Column, note.StartTime, note is BmsLongNote hold ? hold.EndTime : note.StartTime));
        }

        var rating = BmsStarRatingProcessor.Compute(timings, bmsBeatmap.LayoutVariant, hitLeniency, clockRate, CalculationCancellationToken);
        return new DifficultyAttributes(mods, rating.StarRating)
        {
            MaxCombo = comboForChain(chain),
        };
    }

    // Required by the base class; BMS computes attributes without Skills or their object wrappers.
    protected override IEnumerable<DifficultyHitObject> CreateDifficultyHitObjects(IBeatmap beatmap, Mod[] mods) => [];

    protected override Skill[] CreateSkills(IBeatmap beatmap, Mod[] mods)
    {
        CalculationCancellationToken.ThrowIfCancellationRequested();
        var bmsBeatmap = (BmsBeatmap)beatmap;
        var profile = GameplayProfile.FromMods(mods);
        var compiled = new BmsEngineChart(bmsBeatmap, profile);
        comboForChain = compiled.Chart.ScorePlan.ComboForChain;
        chainContributions = compiled.Chart.ScorePlan.ChainContributions(id => compiled.Objects[id]);
        hitLeniency = chainContributions.Count == 0 ? 0 : BmsHitLeniency.FromGreatWindow(profile.RatingWindowFor(bmsBeatmap));
        return [];
    }
}
