using RhythmEngine.Core;
using osu.Framework.Bindables;
using osu.Game.Beatmaps;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Scoring.Gauge;
using osu.Game.Rulesets.BmsRuleset.Localisation;
using osuTK.Graphics;

namespace osu.Game.Rulesets.BmsRuleset.Gameplay.Scoring;

/// <summary>Projects profile health into the HUD and retains the seed used when rebuilding an attempt.</summary>
internal class GameplayHealth(BindableDouble health)
{
    /// <summary>Framework health value shared with the active health processor.</summary>
    protected BindableDouble Health { get; } = health;

    /// <summary>HUD fill style, initially a fixed white bar for a single gauge.</summary>
    internal Bindable<BmsGaugeDisplayProfile> DisplayProfile { get; } = new(new BmsGaugeDisplayProfile(null, false, BmsGaugeColourMode.Fixed, Color4.White));

    /// <summary>Attempt seed restored on a replay rewind.</summary>
    private HealthState initialState;

    /// <summary>Most recently published health, including any layered gauges and failure latches.</summary>
    internal HealthState CurrentState { get; private set; }

    internal virtual GameplayHealthHistoryEvent CaptureHistory(double time, bool cleared)
        => new(time, CurrentState, [new(BmsStrings.Health, DisplayProfile.Value.FillColour, CurrentState.Value, CurrentState.HasFailed, cleared)], 0);

    internal virtual HealthConfiguration CreateConfiguration(BmsEngineChart compiled)
    {
        initialState = compiled.Configuration.Health.InitialState;
        Apply(initialState);
        return compiled.Configuration.Health;
    }

    internal virtual void Apply(HealthState state)
    {
        CurrentState = state;
        Health.Value = state.Value;
    }

    internal virtual void Reset() => Apply(initialState);

    internal virtual void ApplyBeatmap(IBeatmap beatmap)
    {
    }

    internal virtual void ResolveEndResult()
    {
    }
}
