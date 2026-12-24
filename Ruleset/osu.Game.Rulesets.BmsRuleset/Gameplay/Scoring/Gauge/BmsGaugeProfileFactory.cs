using System;
using RhythmEngine.Profiles.Bms;
using osu.Framework.Localisation;
using osu.Game.Rulesets.BmsRuleset.Localisation;
using osuTK.Graphics;

namespace osu.Game.Rulesets.BmsRuleset.Gameplay.Scoring.Gauge;

public static class BmsGaugeProfileFactory
{
    internal static LocalisableString NameFor(BmsGaugeType type) => BmsStrings.GaugeName(type.ToString().ToLowerInvariant());

    internal static Color4 HistoryColourFor(BmsGaugeType type) => type switch
    {
        BmsGaugeType.AssistEasy => new Color4(75, 210, 235, 255),
        BmsGaugeType.Easy => new Color4(75, 150, 255, 255),
        _ => CreateDisplay(type, Create(type)).FillColour,
    };
    public static BmsGaugeProfile Create(BmsGaugeType type, BmsGaugeProfileFamily family = BmsGaugeProfileFamily.SevenKeys)
        => BmsGaugeProfiles.Create((BmsGauge)type, family);

    public static BmsGaugeDisplayProfile CreateDisplay(BmsGaugeType type, BmsGaugeProfile profile)
    {
        if (profile.Algorithm == BmsGaugeAlgorithm.Total)
            return new BmsGaugeDisplayProfile(profile.ClearThreshold, true, BmsGaugeColourMode.GrooveDynamic, new Color4(45, 225, 80, 255), profile.InitialHealth);

        var (setting, colour) = type switch
        {
            BmsGaugeType.Hard or BmsGaugeType.Class => (BmsGaugeType.Hard, new Color4(220, 55, 50, 255)),
            BmsGaugeType.ExHard or BmsGaugeType.ExClass => (BmsGaugeType.ExHard, new Color4(195, 55, 210, 255)),
            BmsGaugeType.Hazard or BmsGaugeType.ExHardClass => (BmsGaugeType.Hazard, new Color4(255, 215, 0, 255)),
            _ => throw new ArgumentOutOfRangeException(nameof(type), type, null),
        };
        return new BmsGaugeDisplayProfile(null, false, BmsGaugeColourMode.Fixed, colour, profile.InitialHealth) { FillSetting = setting };
    }
}
