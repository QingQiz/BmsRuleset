using System;
using System.Collections.Generic;
using System.Linq;
using RhythmEngine.Profiles.Common;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement.Profiles;
using osu.Framework.Bindables;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Localisation;
using osu.Game.Beatmaps;
using osu.Game.Configuration;
using osu.Game.Rulesets.BmsRuleset.Beatmaps;
using osu.Game.Rulesets.BmsRuleset.Beatmaps.Objects;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Mods.Gauge;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Mods.LongNoteMode;
using osu.Game.Rulesets.BmsRuleset.Localisation;
using osu.Game.Rulesets.BmsRuleset.UI.Icons;
using osu.Game.Rulesets.Mods;

namespace osu.Game.Rulesets.BmsRuleset.Gameplay.Mods.Profiles;

public partial class BmsModLr2 : Mod, IGameplayProfileMod,
                         IApplicableAfterBeatmapConversion, IApplicableToScoreSelection,
                         IApplicableToDifficulty, IScoreSelectionRule, IRequiresStandardLongNotes
{
    public override string Name => BmsStrings.ModLr2Name.ToString();

    public override string Acronym => "R2";

    public override LocalisableString Description => BmsStrings.ModLr2;

    public override ModType Type => ModType.Fun;

    public override IconUsage? Icon => BmsIcons.Lr2;

    [SettingSource(typeof(BmsStrings), nameof(BmsStrings.Lr2UseOriginal), nameof(BmsStrings.Lr2UseOriginalDescription))]
    public BindableBool UseOriginal { get; } = new();

    LocalisableString IGameplayProfileMod.GetProfileSummary(IBeatmapInfo beatmapInfo)
        => UseOriginal.Value ? BmsStrings.Lr2Beta3 : BmsStrings.Lr2Oraja;

    public override Type[] IncompatibleMods => UseOriginal.Value
        ? [typeof(BmsModChargeNote), typeof(BmsModHellChargeNote), typeof(BmsModNoBad), typeof(BmsModNoGood), typeof(BmsModNoGreat),
            typeof(BmsModAssistEasyGauge), typeof(BmsModExHardGauge)]
        : [typeof(BmsModChargeNote), typeof(BmsModHellChargeNote)];

    public IScoreSelectionRule ScoreSelectionRule => this;

    bool IScoreSelectionRule.IsScoreEligible(IReadOnlyList<Mod> scoreMods, IReadOnlyList<Mod> selectedMods)
        => EqualityComparer<Mod>.Default.Equals(
            scoreMods.OfType<BmsModLr2>().FirstOrDefault(), selectedMods.OfType<BmsModLr2>().FirstOrDefault());

    GameplayProfile IApplicableToGameplayProfile.ApplyToGameplayProfile(GameplayProfile profile, IEnumerable<Mod> mods)
        => UseOriginal.Value
            ? Lr2Beta3GameplayProfile.ORIGINAL
            : new Lr2OrajaGameplayProfile(((BmsGameplayProfile)profile).JudgementModifiers);

    public void ApplyToBeatmap(IBeatmap beatmap)
    {
        if (beatmap is BmsBeatmap bmsBeatmap)
        {
            if (UseOriginal.Value)
                bmsBeatmap.HitObjects.RemoveAll(note => note is BmsLandmine);

            bmsBeatmap.LockedLongNoteMode = BmsLongNoteMode.LongNote;
            foreach (var note in bmsBeatmap.HitObjects.OfType<BmsLongNote>())
                note.Kind = KeyNoteKind.Hold;
        }
    }

    public void ApplyToDifficulty(BeatmapDifficulty difficulty) => difficulty.DrainRate = (float)BmsLongNoteMode.LongNote;
}
