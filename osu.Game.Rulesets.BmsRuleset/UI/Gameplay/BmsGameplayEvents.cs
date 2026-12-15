using System;
using osu.Game.Rulesets.Scoring;

namespace osu.Game.Rulesets.BmsRuleset.UI.Gameplay;

/// <summary>Direction of a timed hit. None denotes an exact or untimed judgement.</summary>
public enum BmsTimingDirection
{
    None,
    Fast,
    Slow,
}

/// <param name="Result">Grade displayed for this settlement, including combined holds.</param>
/// <param name="Column">Zero-based logical column before visual ordering.</param>
/// <param name="Direction">Timing direction after applying the active profile's FAST/SLOW rules.</param>
public readonly record struct BmsDisplayedJudgement(HitResult Result, int Column, BmsTimingDirection Direction);

public sealed class BmsGameplayEvents
{
    internal void RaiseText(string text) => Text?.Invoke(text);

    internal void RaiseScrollSpeedChanged(double multiplier) => ScrollSpeedChanged?.Invoke(multiplier);

    internal void RaiseJudgementDisplayed(BmsDisplayedJudgement judgement) => JudgementDisplayed?.Invoke(judgement);

    internal void RaiseReplaySeeked() => ReplaySeeked?.Invoke();

    public event Action<string>? Text;

    public event Action<double>? ScrollSpeedChanged;

    public event Action<BmsDisplayedJudgement>? JudgementDisplayed;

    public event Action? ReplaySeeked;
}
