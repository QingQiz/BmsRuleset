using osuTK.Graphics;

namespace osu.Game.Rulesets.BmsRuleset.Gameplay.Scoring.Gauge;

/// <param name="ClearThreshold">Minimum final fraction for a recovery gauge, otherwise null.</param>
/// <param name="ShowClearLine">Whether the HUD marks the clear threshold.</param>
/// <param name="ColourMode">Whether the gauge uses a fixed fill or changes colour with health.</param>
/// <param name="FillColour">Default fill before user colour overrides.</param>
/// <param name="RedZoneThreshold">Fraction below which a dynamic gauge uses its low colour, by default 20%.</param>
public readonly record struct BmsGaugeDisplayProfile(
    double? ClearThreshold,
    bool ShowClearLine,
    BmsGaugeColourMode ColourMode,
    Color4 FillColour,
    double RedZoneThreshold = 0.2
)
{
    /// <summary>Fixed fill setting shared by normal and course gauges, or null for a profile-defined colour.</summary>
    internal BmsGaugeType? FillSetting { get; init; }
}
