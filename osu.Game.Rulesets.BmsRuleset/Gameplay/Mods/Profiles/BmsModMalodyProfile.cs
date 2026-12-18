using System;
using System.Collections.Generic;
using System.Linq;
using RhythmEngine.Core;
using RhythmEngine.Profiles.Common;
using RhythmEngine.Profiles.Malody;
using osu.Framework.Bindables;
using osu.Framework.Extensions;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Localisation;
using osu.Game.Beatmaps;
using osu.Game.Configuration;
using osu.Game.Rulesets.BmsRuleset.Beatmaps;
using osu.Game.Rulesets.BmsRuleset.Beatmaps.Objects;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement.Profiles;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Mods.Gauge;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Mods.LongNoteMode;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Scoring;
using osu.Game.Rulesets.BmsRuleset.Localisation;
using osu.Game.Rulesets.BmsRuleset.UI.Icons;
using osu.Game.Rulesets.Difficulty;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Scoring;

namespace osu.Game.Rulesets.BmsRuleset.Gameplay.Mods.Profiles;

public enum BmsMalodyClient
{
    [LocalisableDescription(typeof(BmsStrings), nameof(BmsStrings.MalodyClassicPc))]
    ClassicPc = MalodyClient.ClassicPc,

    [LocalisableDescription(typeof(BmsStrings), nameof(BmsStrings.MalodyClassicMobile))]
    ClassicMobile = MalodyClient.ClassicMobile,

    [LocalisableDescription(typeof(BmsStrings), nameof(BmsStrings.MalodyVStandard))]
    VStandard = MalodyClient.VStandard,

    [LocalisableDescription(typeof(BmsStrings), nameof(BmsStrings.MalodyVPro))]
    VPro = MalodyClient.VPro,
}

public enum BmsMalodyJudge
{
    [LocalisableDescription(typeof(BmsStrings), nameof(BmsStrings.MalodyAmateur))]
    Amateur = MalodyJudge.Amateur,

    [LocalisableDescription(typeof(BmsStrings), nameof(BmsStrings.MalodyBeginner))]
    Beginner = MalodyJudge.Beginner,

    [LocalisableDescription(typeof(BmsStrings), nameof(BmsStrings.MalodyClimber))]
    Climber = MalodyJudge.Climber,

    [LocalisableDescription(typeof(BmsStrings), nameof(BmsStrings.MalodyDancer))]
    Dancer = MalodyJudge.Dancer,

    [LocalisableDescription(typeof(BmsStrings), nameof(BmsStrings.MalodyExpert))]
    Expert = MalodyJudge.Expert,
}

public sealed class BmsModMalodyProfile : Mod, IGameplayProfileMod, IApplicableAfterBeatmapConversion, IApplicableToDifficulty,
                                            IApplicableToScoreSelection, IScoreSelectionRule, IRequiresStandardLongNotes
{
    public override string Name => BmsStrings.ModMalodyProfileName.ToString();

    public override string Acronym => BmsStrings.ModMalodyProfileAcronym.ToString();

    public override LocalisableString Description => BmsStrings.ModMalodyProfile;

    public override ModType Type => ModType.Fun;

    public override IconUsage? Icon => BmsIcons.Malody;

    [SettingSource(typeof(BmsStrings), nameof(BmsStrings.MalodyClient), nameof(BmsStrings.MalodyClientDescription))]
    public Bindable<BmsMalodyClient> Client { get; } = new(BmsMalodyClient.ClassicPc);

    [SettingSource(typeof(BmsStrings), nameof(BmsStrings.MalodyJudge), nameof(BmsStrings.MalodyJudgeDescription))]
    public Bindable<BmsMalodyJudge> Judge { get; } = new(BmsMalodyJudge.Climber);

    LocalisableString IGameplayProfileMod.GetProfileSummary(IBeatmapInfo beatmapInfo)
        => BmsStrings.MalodyProfileSummary(Client.Value.GetLocalisableDescription(), Judge.Value.GetLocalisableDescription());

    public override Type[] IncompatibleMods =>
    [
        typeof(IApplicableToGameplayProfile), typeof(BmsModChargeNote), typeof(BmsModHellChargeNote),
        typeof(BmsModGauge), typeof(BmsModAutoGauge),
    ];

    protected override LocalisableString GetSettingTooltipText(IBindable bindable) => bindable switch
    {
        Bindable<BmsMalodyClient> client => client.Value.GetLocalisableDescription(),
        Bindable<BmsMalodyJudge> judge => judge.Value.GetLocalisableDescription(),
        _ => base.GetSettingTooltipText(bindable),
    };

    public IScoreSelectionRule ScoreSelectionRule => this;

    bool IScoreSelectionRule.IsScoreEligible(IReadOnlyList<Mod> scoreMods, IReadOnlyList<Mod> selectedMods)
        => EqualityComparer<Mod>.Default.Equals(scoreMods.OfType<BmsModMalodyProfile>().FirstOrDefault(),
            selectedMods.OfType<BmsModMalodyProfile>().FirstOrDefault());

    GameplayProfile IApplicableToGameplayProfile.ApplyToGameplayProfile(GameplayProfile profile, IEnumerable<Mod> mods)
        => new MalodyGameplayProfile(new MalodyOptions((MalodyClient)Client.Value, (MalodyJudge)Judge.Value));

    public void ApplyToBeatmap(IBeatmap beatmap)
    {
        var bms = (BmsBeatmap)beatmap;
        bms.HitObjects.RemoveAll(note => note is BmsLandmine);
        bms.LockedLongNoteMode = BmsLongNoteMode.LongNote;
        foreach (var hold in bms.HitObjects.OfType<BmsLongNote>())
            hold.Kind = KeyNoteKind.Hold;
    }

    public void ApplyToDifficulty(BeatmapDifficulty difficulty) => difficulty.DrainRate = (float)BmsLongNoteMode.LongNote;

    private sealed class MalodyGameplayProfile(MalodyOptions options) : GameplayProfile(MalodyProfile.GameplayResults, hit_results)
    {
        /// <summary>Malody timing and combo slots. Critical events only update engine counters.</summary>
        private static readonly HitResultMap hit_results = new([
            (MalodyResults.BEST, HitResult.Perfect), (MalodyResults.COOL, HitResult.Great), (MalodyResults.GOOD, HitResult.Good),
            (MalodyResults.MISS, HitResult.Miss), (MalodyResults.HOLD_TICK, HitResult.LargeTickHit), (MalodyResults.HOLD_DROP, HitResult.ComboBreak),
        ], (MalodyResults.CRITICAL, HitResult.None));

        // BMS can carry holds shorter than one engine tick, while Malody requires distinct endpoints.
        internal override (long Start, long End) EngineNoteTimes(KeyNoteKind kind, long start, long end)
            => (start, kind == KeyNoteKind.Hold ? Math.Max(start + 1, end) : end);

        internal override CompiledProfile Compile(BmsHitObject[] objects, KeyChart source, BmsBeatmap beatmap,
                                                  Func<IEnumerable<KeySoundMarker>> collectKeySoundMarkers)
            => MalodyProfile.CompileGameplay(source, options, collectKeySoundMarkers());

        internal override IEnumerable<RulesetBeatmapAttribute> BeatmapAttributes(IBeatmapInfo beatmapInfo, IReadOnlyCollection<Mod> mods, BeatmapDifficulty adjustedDifficulty)
        {
            var judge = (BmsMalodyJudge)options.Judge;
            yield return new RulesetBeatmapAttribute(BmsStrings.MalodyJudge, BmsStrings.MalodyJudgeAcronym.ToString(), (float)judge, (float)judge, (float)MalodyJudge.Expert)
            {
                Description = judge.GetLocalisableDescription(),
                AdditionalMetrics =
                [
                    .. MalodyProfile.HeadWindows(options).Entries.Where(window => window.Result != MalodyResults.MISS)
                        .Select(window => new RulesetBeatmapAttribute.AdditionalMetric(JudgementLabel(HitResultFor(window.Result)),
                            BmsStrings.TimingWindow(Time.ToMilliseconds(window.Early), Time.ToMilliseconds(window.Late)), JudgementColour(HitResultFor(window.Result)))),
                ],
            };
        }

        internal override double RatingWindowFor(BmsBeatmap beatmap)
            => Time.ToMilliseconds(MalodyProfile.HeadWindows(options).Entries.Single(window => window.Result == MalodyResults.COOL).Late);

        internal override double DisplayScore(double score, double engineMaximum) => BmsScoreProcessor.StandardisedScore(score, engineMaximum);

        internal override HitResult CustomJudgementImageSlot(HitResult result) => result == HitResult.Miss ? HitResult.Meh : result;

        internal override LocalisableString JudgementLabel(HitResult result) => result switch
        {
            HitResult.Perfect => BmsStrings.MalodyBest,
            HitResult.Great => BmsStrings.MalodyCool,
            HitResult.Good => BmsStrings.MalodyGood,
            HitResult.Miss => BmsStrings.MalodyMiss,
            _ => BmsStrings.MalodyUnscored,
        };
    }
}
