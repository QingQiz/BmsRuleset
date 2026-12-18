namespace osu.Game.Rulesets.BmsRuleset.IO.Input;

internal interface IBmsActionProducer
{
    /// <summary>Whether the framework may also supply this action from a physical binding.</summary>
    bool AllowPhysicalAction(BmsAction action);

    /// <summary>
    /// Runs at simulation time. The implementation owns its schedule and emits due framework inputs.
    /// </summary>
    void UpdateActions(double time);
}
