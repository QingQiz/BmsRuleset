using RhythmEngine.Core;

namespace RhythmEngine.Profiles.Mania;

/// <summary>Result identities emitted and consumed by the Mania profiles; ordering and scoring remain configured.</summary>
public static class ManiaResults
{
    /// <summary>The highest mania judgement grade.</summary>
    public static readonly ResultId PERFECT = new("perfect");
    /// <summary>The judgement grade immediately below Perfect.</summary>
    public static readonly ResultId GREAT = new("great");
    /// <summary>The judgement grade immediately below Great, also the maximum grade for a recovered osu!stable hold.</summary>
    public static readonly ResultId GOOD = new("good");
    /// <summary>The judgement grade immediately below Good.</summary>
    public static readonly ResultId OK = new("ok");
    /// <summary>The lowest successful grade, also used for a successful osu!lazer tail after a hold interruption or missed head.</summary>
    public static readonly ResultId MEH = new("meh");
    /// <summary>The unsuccessful judgement grade for missed notes or endpoints.</summary>
    public static readonly ResultId MISS = new("miss");
    /// <summary>An osu!stable hold-body tick that adds one combo and can restore health.</summary>
    public static readonly ResultId HOLD_TICK = new("hold-tick");
    /// <summary>An osu!stable hold-body release before the tail window that breaks combo.</summary>
    public static readonly ResultId HOLD_BREAK = new("hold-break");
    /// <summary>An osu!lazer hold-body interruption or retirement event that resets combo.</summary>
    public static readonly ResultId COMBO_BREAK = new("combo-break");
}
