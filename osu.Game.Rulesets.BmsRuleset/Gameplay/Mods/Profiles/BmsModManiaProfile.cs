using System;
using System.Collections.Generic;
using System.Linq;
using RhythmEngine.Profiles.Common;
using RhythmEngine.Profiles.Mania;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Localisation;
using osu.Game.Beatmaps;
using osu.Game.Configuration;
using osu.Game.Online.API;
using osu.Game.Rulesets.BmsRuleset.Beatmaps;
using osu.Game.Rulesets.BmsRuleset.Beatmaps.Objects;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement.Profiles;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Mods.Gauge;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Mods.LongNoteMode;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Mods.Randomisation;
using osu.Game.Rulesets.BmsRuleset.Localisation;
using osu.Game.Rulesets.BmsRuleset.UI.Settings.Components;
using osu.Game.Rulesets.Difficulty;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;
using osu.Game.Rulesets.BmsRuleset.UI.Icons;

namespace osu.Game.Rulesets.BmsRuleset.Gameplay.Mods.Profiles;

public partial class BmsModManiaProfile : Mod, IGameplayProfileMod, IApplicableAfterBeatmapConversion, IApplicableToScoreSelection, IRequiresStandardLongNotes
{
    private const float default_difficulty = 8;

    public override string Name => BmsStrings.ModManiaProfileName.ToString();

    public override string Acronym => "OM";

    public override LocalisableString Description => BmsStrings.ModManiaProfile;

    public override ModType Type => ModType.Fun;

    public override IconUsage? Icon => BmsIcons.Mania;

    [SettingSource(typeof(BmsStrings), nameof(BmsStrings.ManiaOverallDifficulty), nameof(BmsStrings.ManiaDifficultyDescription), SettingControlType = typeof(ManiaDifficultySettingsControl))]
    public DifficultyBindable OverallDifficulty { get; } = new()
    {
        Precision = 0.1f,
        ReadCurrentFromDifficulty = difficulty => difficulty.OverallDifficulty,
    };

    [SettingSource(typeof(BmsStrings), nameof(BmsStrings.ManiaDrainRate), nameof(BmsStrings.ManiaDifficultyDescription), SettingControlType = typeof(ManiaDifficultySettingsControl))]
    public DifficultyBindable DrainRate { get; } = new()
    {
        Precision = 0.1f,
        ReadCurrentFromDifficulty = difficulty => difficulty.DrainRate,
    };

    [SettingSource(typeof(BmsStrings), nameof(BmsStrings.ManiaUseLazer), nameof(BmsStrings.ManiaUseLazerDescription))]
    public BindableBool UseLazer { get; } = new(true);

    LocalisableString IGameplayProfileMod.GetProfileSummary(IBeatmapInfo beatmapInfo)
        => BmsStrings.ManiaProfileSummary(UseLazer.Value ? BmsStrings.ManiaLazer : BmsStrings.ManiaStable, resolveOd(beatmapInfo, OverallDifficulty.Value));

    private static float resolveOd(IBeatmapInfo beatmapInfo, float? configured = null)
        => configured ?? (beatmapInfo is { Ruleset.OnlineID: 3 } ? beatmapInfo.Difficulty.OverallDifficulty : default_difficulty);

    [SettingSource(null, SettingControlType = typeof(BmsHiddenSetting<bool>))]
    public BindableBool ClassicHitWindows { get; } = new();

    public override IEnumerable<(LocalisableString setting, LocalisableString value)> SettingDescription
        => base.SettingDescription.Where(setting => setting.setting != (LocalisableString)string.Empty);

    public override Type[] IncompatibleMods =>
    [
        typeof(BmsModAssistEasyGauge), typeof(BmsModEasyGauge), typeof(BmsModHardGauge),
        typeof(BmsModExHardGauge), typeof(BmsModHazardGauge), typeof(BmsModAutoGauge),
        typeof(IApplicableToGameplayProfile), typeof(BmsModLongNoteModeBase),
    ];

    public IScoreSelectionRule ScoreSelectionRule => BmsModTypeScoreSelectionRule<BmsModManiaProfile>.REDUCTION;

    internal static Mod[] FromNativeScore(Mod[] mods)
    {
        var difficulty = mods.OfType<ModDifficultyAdjust>().FirstOrDefault();
        return
        [
            .. mods.Select(toDisplayMod),
            new BmsModHideScratch(),
            new BmsModManiaProfile
            {
                OverallDifficulty = { Value = difficulty?.OverallDifficulty.Value },
                DrainRate = { Value = difficulty?.DrainRate.Value },
            },
        ];
    }

    // Only translate shared meanings. Mania NR (No Release) is unrelated to BMS NR (Note Random).
    private static Mod toDisplayMod(Mod mod) => mod.Acronym switch
    {
        "DT" or "HT" or "MR" or "IN" or "AT" => new APIMod(mod).ToMod(new BmsRuleset()),
        "NC" when mod is ModNightcore nc => new BmsModDoubleTime { SpeedChange = { Value = nc.SpeedChange.Value }, AdjustPitch = { Value = true } },
        "DC" when mod is ModDaycore dc => new BmsModHalfTime { SpeedChange = { Value = dc.SpeedChange.Value }, AdjustPitch = { Value = true } },
        "CS" => new BmsModConstant(),
        "RD" when mod is ModRandom { Seed.Value: int seed } => maniaLaneOrder(seed),
        _ => mod,
    };

    private static BmsModLaneRandom maniaLaneOrder(int seed)
    {
        // Mania sorts by seeded random keys; a BMS shuffle with the same seed would change lanes.
        var random = new Random(seed);
        return new BmsModLaneRandom { LaneOrder = { Value = string.Join(',', Enumerable.Range(1, 7).OrderBy(_ => random.Next()).Prepend(0)) } };
    }

    GameplayProfile IApplicableToGameplayProfile.ApplyToGameplayProfile(GameplayProfile profile, IEnumerable<Mod> mods)
    {
        // Mania compensates fixed rate mods in chart time so the real-time window stays consistent.
        var clockRate = mods.OfType<ModRateAdjust>().FirstOrDefault()?.SpeedChange.Value ?? 1;
        return new ManiaGameplayProfile(OverallDifficulty.Value, DrainRate.Value, UseLazer.Value, clockRate, ClassicHitWindows.Value);
    }

    void IApplicableToGameplayProfile.ConfigureScoreMultipliers(BmsScoreMultiplierCalculator calculator)
    {
        calculator.RegisterCombination<BmsModManiaProfile, BmsModDoubleTime>((profile, _) => profile.UseLazer.Value ? 1 : 2);
        calculator.RegisterCombination<BmsModManiaProfile, BmsModHalfTime>((profile, halfTime) => profile.UseLazer.Value
            ? 0.6 + ((int)(halfTime.SpeedChange.Value * 10) / 10.0 - 1)
            : 0.5);
    }

    public void ApplyToBeatmap(IBeatmap beatmap)
    {
        var bms = (BmsBeatmap)beatmap;
        // Conversion mods can create more holds after this profile has normalised the existing objects.
        bms.LockedLongNoteMode = BmsLongNoteMode.LongNote;
        bms.HitObjects.RemoveAll(note => note is BmsLandmine);

        foreach (var note in bms.HitObjects)
        {
            if (note is BmsLongNote hold)
                hold.Kind = KeyNoteKind.Hold;
        }
    }

    private partial class ManiaDifficultySettingsControl : DifficultyAdjustSettingsControl
    {
        [Resolved]
        private IBindable<WorkingBeatmap> beatmap { get; set; } = null!;

        private DifficultyBindable? source;
        private Func<IBeatmapDifficultyInfo, float> readOriginal = null!;
        private float currentDefault = default_difficulty;

        public override Bindable<float?> Current
        {
            get => base.Current;
            set
            {
                source?.UnbindAll();
                source = (DifficultyBindable)value.GetBoundCopy();
                readOriginal = source.ReadCurrentFromDifficulty!;
                source.ReadCurrentFromDifficulty = _ => currentDefault;
                base.Current = source;
            }
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();
            beatmap.BindValueChanged(change =>
            {
                // Bound copies notify in different orders; the event owns the new source metadata.
                currentDefault = change.NewValue.BeatmapInfo.Ruleset.OnlineID == 3
                    ? readOriginal(change.NewValue.BeatmapInfo.Difficulty)
                    : default_difficulty;
                Current.TriggerChange();
            }, true);
        }

        protected override void Dispose(bool isDisposing)
        {
            source?.UnbindAll();
            base.Dispose(isDisposing);
        }
    }

    private sealed class ManiaGameplayProfile(float? overallDifficulty, float? drainRate, bool useLazer, double clockRate, bool classicHitWindows)
        : GameplayProfile(useLazer ? ManiaProfiles.LazerResults : ManiaProfiles.StableResults, hit_results)
    {
        /// <summary>Stable and lazer store their distinct break events in the same ComboBreak slot.</summary>
        private static readonly HitResultMap hit_results = new([
            (ManiaResults.PERFECT, HitResult.Perfect), (ManiaResults.GREAT, HitResult.Great), (ManiaResults.GOOD, HitResult.Good),
            (ManiaResults.OK, HitResult.Ok), (ManiaResults.MEH, HitResult.Meh), (ManiaResults.MISS, HitResult.Miss),
            (ManiaResults.HOLD_TICK, HitResult.LargeTickHit), (ManiaResults.COMBO_BREAK, HitResult.ComboBreak),
        ], (ManiaResults.HOLD_BREAK, HitResult.ComboBreak));

        private static float originalHp(IBeatmapInfo beatmapInfo)
            => beatmapInfo is { Ruleset.OnlineID: 3 } ? beatmapInfo.Difficulty.DrainRate : default_difficulty;

        internal override void AdjustDisplayDifficulty(IBeatmapInfo beatmapInfo, BeatmapDifficulty difficulty)
        {
            difficulty.OverallDifficulty = resolveOd(beatmapInfo, overallDifficulty);
            difficulty.DrainRate = drainRate ?? originalHp(beatmapInfo);
        }

        internal override IEnumerable<RulesetBeatmapAttribute> BeatmapAttributes(IBeatmapInfo beatmapInfo, IReadOnlyCollection<Mod> mods, BeatmapDifficulty adjustedDifficulty)
        {
            yield return new RulesetBeatmapAttribute(BmsStrings.DifficultyAttributeLabel("od"), BmsStrings.DifficultyAttributeAcronym("od").ToString(),
                resolveOd(beatmapInfo), adjustedDifficulty.OverallDifficulty, 10)
            {
                Description = BmsStrings.ManiaOverallDifficultyDescription,
                AdditionalMetrics = ManiaProfiles.CreateHitWindows(new ManiaOptions(adjustedDifficulty.OverallDifficulty, ClassicHitWindows: classicHitWindows), !useLazer).Entries
                    .Select(window => new RulesetBeatmapAttribute.AdditionalMetric(JudgementLabel(HitResultFor(window.Result)),
                        BmsStrings.TimingWindow(window.Early / 1000.0, window.Late / 1000.0), JudgementColour(HitResultFor(window.Result)))).ToArray(),
            };
            yield return new RulesetBeatmapAttribute(BmsStrings.DifficultyAttributeLabel("hp"), BmsStrings.DifficultyAttributeAcronym("hp").ToString(),
                originalHp(beatmapInfo), adjustedDifficulty.DrainRate, 10)
            {
                Description = BmsStrings.ManiaDrainRateDescription,
            };
        }

        internal override double RatingWindowFor(BmsBeatmap beatmap)
            => ManiaProfiles.CreateHitWindows(new ManiaOptions(resolveOd(beatmap.BeatmapInfo, overallDifficulty), ClassicHitWindows: classicHitWindows), !useLazer)
                .Entries.Single(window => window.Result == ManiaResults.GREAT).Late / 1000.0;

        internal override CompiledProfile Compile(BmsHitObject[] objects, KeyChart source, BmsBeatmap beatmap,
                                                  Func<IEnumerable<KeySoundMarker>> collectKeySoundMarkers)
        {
            var options = new ManiaOptions(resolveOd(beatmap.BeatmapInfo, overallDifficulty), drainRate ?? originalHp(beatmap.BeatmapInfo), ClockRate: clockRate, ClassicHitWindows: classicHitWindows, FrameJudgements: useLazer);
            return useLazer ? ManiaProfiles.CreateLazer(source, options) : ManiaProfiles.CreateStable(source, options);
        }

        internal override LocalisableString JudgementLabel(HitResult result) => BmsStrings.ManiaJudgement(result);
    }
}
