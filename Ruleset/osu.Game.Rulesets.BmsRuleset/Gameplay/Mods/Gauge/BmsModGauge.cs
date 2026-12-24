using System;
using System.Collections.Generic;
using System.Linq;
using RhythmEngine.Profiles.Bms;
using osu.Framework.Bindables;
using osu.Framework.Localisation;
using osu.Game.Configuration;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Scoring;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Scoring.Gauge;
using osu.Game.Rulesets.BmsRuleset.Localisation;
using osu.Game.Rulesets.BmsRuleset.UI.Settings.Components;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Scoring;

namespace osu.Game.Rulesets.BmsRuleset.Gameplay.Mods.Gauge;

public abstract class BmsModGauge : Mod, IApplicableToHealthProcessor
{
    private static readonly Type[] gauge_mod_types =
    [
        typeof(BmsModAssistEasyGauge),
        typeof(BmsModEasyGauge),
        typeof(BmsModHardGauge),
        typeof(BmsModExHardGauge),
        typeof(BmsModHazardGauge),
        typeof(BmsModClassGauge),
        typeof(BmsModExClassGauge),
        typeof(BmsModExHardClassGauge),
    ];

    private static readonly Dictionary<BmsGaugeType, Type> gauge_mod_by_type = buildGaugeModByType();

    public abstract BmsGaugeType GaugeType { get; }

    [SettingSource(typeof(BmsStrings), nameof(BmsStrings.CourseInitialHealth), SettingControlType = typeof(BmsHiddenSetting<double?>))]
    public Bindable<double?> InitialHealth { get; } = new();

    [SettingSource(typeof(BmsStrings), nameof(BmsStrings.CourseGaugeProfile), SettingControlType = typeof(BmsHiddenSetting<BmsGaugeProfileFamily?>))]
    public Bindable<BmsGaugeProfileFamily?> GaugeProfileFamily { get; } = new();

    public override IEnumerable<(LocalisableString setting, LocalisableString value)> SettingDescription => [];

    public override Type[] IncompatibleMods => gauge_mod_types.Where(t => t != GetType()).ToArray();

    internal static void ApplyReplayGauges(GameplayHealth model, IReadOnlyList<Mod> mods,
                                           IReadOnlyList<BmsGaugeStateSnapshot>? courseStates = null, BmsGaugeProfileFamily? courseFamily = null)
    {
        if (model is not BmsGaugeController health)
            return;

        // Inherited gauges already identify the surviving layers; replay mods describe the original selection.
        if (courseStates != null)
        {
            health.SeedGauges(courseStates, courseFamily);
            return;
        }

        // An extra tier on an Auto Gauge score records the outcome, not a second starting gauge.
        if (mods.OfType<BmsModAutoGauge>().FirstOrDefault() is { } autoGauge)
            autoGauge.Configure(health);
        else
        {
            foreach (var gauge in mods.OfType<BmsModGauge>())
                gauge.configure(health);
        }
    }

    public void ApplyToHealthProcessor(HealthProcessor healthProcessor)
    {
        // A tier stored alongside Auto Gauge is an attribution, regardless of framework callback order.
        if (healthProcessor is BmsHealthProcessor { Model: BmsGaugeController health } processor && !processor.Mods.Any(mod => mod is BmsModAutoGauge))
            configure(health);
    }

    private void configure(BmsGaugeController health) => health.SetGaugeType(GaugeType, GaugeProfileFamily.Value, InitialHealth.Value);

    public static BmsModGauge? CreateForType(BmsGaugeType type) =>
        gauge_mod_by_type.TryGetValue(type, out var t) ? (BmsModGauge)Activator.CreateInstance(t)! : null;

    private static Dictionary<BmsGaugeType, Type> buildGaugeModByType()
    {
        var map = new Dictionary<BmsGaugeType, Type>();
        foreach (var t in gauge_mod_types)
            map[((BmsModGauge)Activator.CreateInstance(t)!).GaugeType] = t;
        return map;
    }

    protected static LocalisableString GaugeDescription(string label)
        => BmsStrings.GaugeDescription(label);
}
