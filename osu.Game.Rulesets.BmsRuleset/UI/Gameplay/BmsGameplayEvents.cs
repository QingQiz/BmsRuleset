using System;
using osu.Game.Rulesets.Scoring;

namespace osu.Game.Rulesets.BmsRuleset.UI.Gameplay;

public sealed class BmsGameplayEvents
{
    internal void RaiseText(string text) => Text?.Invoke(text);

    internal void RaiseScrollSpeedChanged(double multiplier) => ScrollSpeedChanged?.Invoke(multiplier);

    internal void RaiseJudgementDisplayed(HitResult result) => JudgementDisplayed?.Invoke(result);

    internal void RaiseReplaySeeked() => ReplaySeeked?.Invoke();

    public event Action<string>? Text;

    public event Action<double>? ScrollSpeedChanged;

    public event Action<HitResult>? JudgementDisplayed;

    public event Action? ReplaySeeked;
}
