using System;
using System.Collections.Generic;
using System.Linq;
using RhythmEngine.Profiles.Bms;
using osu.Framework.Bindables;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Localisation;
using osu.Game.Configuration;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Scoring;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Scoring.Gauge;
using osu.Game.Rulesets.BmsRuleset.Localisation;
using osu.Game.Rulesets.BmsRuleset.UI.Settings.Components;
using osu.Game.Rulesets.BmsRuleset.UI.Icons;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;

namespace osu.Game.Rulesets.BmsRuleset.Gameplay.Mods.Gauge;

public class BmsModAutoGauge : Mod, IApplicableToHealthProcessor, IApplicableToScorePopulation
{
    public override string Name => "Auto Gauge";

    public override string Acronym => "AG";

    public override IconUsage? Icon => BmsIcons.AutoGauge;

    public override LocalisableString Description => BmsStrings.ModAutoGauge;

    public override ModType Type => ModType.Automation;

    [SettingSource(typeof(BmsStrings), nameof(BmsStrings.CourseInitialHealth), SettingControlType = typeof(BmsHiddenSetting<double?>))]
    public Bindable<double?> ClassHealth { get; } = new();

    [SettingSource(typeof(BmsStrings), nameof(BmsStrings.CourseInitialHealth), SettingControlType = typeof(BmsHiddenSetting<double?>))]
    public Bindable<double?> ExClassHealth { get; } = new();

    [SettingSource(typeof(BmsStrings), nameof(BmsStrings.CourseInitialHealth), SettingControlType = typeof(BmsHiddenSetting<double?>))]
    public Bindable<double?> ExHardClassHealth { get; } = new();

    [SettingSource(typeof(BmsStrings), nameof(BmsStrings.CourseGaugeProfile), SettingControlType = typeof(BmsHiddenSetting<BmsGaugeProfileFamily?>))]
    public Bindable<BmsGaugeProfileFamily?> GaugeProfileFamily { get; } = new();

    public override IEnumerable<(LocalisableString setting, LocalisableString value)> SettingDescription => [];

    // A saved score can also carry the tier that determined its clear.
    public override Type[] IncompatibleMods { get; } = [];

    /// <summary>
    ///     The regular gameplay chain used by Auto Gauge, hardest first.
    /// </summary>
    internal static readonly BmsGaugeType[] AUTO_GAUGE_CHAIN =
    [
        BmsGaugeType.Hazard,
        BmsGaugeType.ExHard,
        BmsGaugeType.Hard,
        BmsGaugeType.Normal,
        BmsGaugeType.Easy,
        BmsGaugeType.AssistEasy,
    ];

    internal static readonly BmsGaugeType[] COURSE_AUTO_GAUGE_CHAIN =
    [
        BmsGaugeType.ExHardClass,
        BmsGaugeType.ExClass,
        BmsGaugeType.Class,
    ];

    /// <summary>Owner of the current gauge model. A stored score can retain its mods beyond the player's lifetime.</summary>
    private WeakReference<BmsHealthProcessor>? processor;

    public void ApplyToHealthProcessor(HealthProcessor healthProcessor)
    {
        if (healthProcessor is BmsHealthProcessor { Model: BmsGaugeController bmsHp } live)
        {
            processor = new WeakReference<BmsHealthProcessor>(live);
            Configure(bmsHp);
        }
    }

    internal void Configure(BmsGaugeController bmsHp)
    {
        if (ClassHealth.Value == null && ExClassHealth.Value == null && ExHardClassHealth.Value == null)
        {
            bmsHp.SetGaugeTypes(AUTO_GAUGE_CHAIN);
            return;
        }

        // An absent course seed means that tier failed on an earlier stage.
        (BmsGaugeType Type, double? Health)[] selected =
        [
            (BmsGaugeType.Class, ClassHealth.Value),
            (BmsGaugeType.ExClass, ExClassHealth.Value),
            (BmsGaugeType.ExHardClass, ExHardClassHealth.Value),
        ];
        bmsHp.SeedGauges(selected.Where(state => state.Health.HasValue)
            .Select(state => new BmsGaugeStateSnapshot(state.Type, state.Health!.Value, false)), GaugeProfileFamily.Value);
    }

    public void ApplyToScore(ScoreInfo score)
    {
        if (processor == null || !processor.TryGetTarget(out var live) || live.Model is not BmsGaugeController gauge)
            return;

        applyResult(score, gauge.WorstGaugeType);
    }

    internal static void ApplyReplayResult(ScoreInfo score, BmsGaugeSnapshot? ending)
    {
        if (ending == null || !score.Mods.Any(mod => mod is BmsModAutoGauge))
            return;

        var index = ending.Gauges.GetResultLayerIndex(ending.Health);
        applyResult(score, (BmsGaugeType)ending.Gauges.Layers[index].Type);
    }

    private static void applyResult(ScoreInfo score, BmsGaugeType type)
    {
        // Normal is represented by AG alone, so an earlier attribution must be removed.
        var mod = BmsModGauge.CreateForType(type);
        var selection = score.Mods.Where(m => m is not BmsModGauge);
        score.Mods = mod == null ? [.. selection] : [.. selection, mod];
    }
}
