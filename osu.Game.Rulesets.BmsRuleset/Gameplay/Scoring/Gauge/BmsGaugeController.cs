using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using RhythmEngine.Core;
using RhythmEngine.Profiles.Bms;
using osu.Framework.Bindables;
using osu.Framework.Localisation;
using osu.Game.Beatmaps;
using osu.Game.Rulesets.BmsRuleset.Beatmaps;
using osu.Game.Rulesets.BmsRuleset.BmsParser;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement.Profiles;
using osuTK.Graphics;

namespace osu.Game.Rulesets.BmsRuleset.Gameplay.Scoring.Gauge;

internal sealed class BmsGaugeController : GameplayHealth
{
    /// <summary>Chart-independent graph colours and localisable names, shared by every history sample.</summary>
    private static readonly FrozenDictionary<BmsGauge, (LocalisableString Name, Color4 Colour)> history_styles =
        Enum.GetValues<BmsGaugeType>().ToFrozenDictionary(type => (BmsGauge)type,
            type => (BmsGaugeProfileFactory.NameFor(type), BmsGaugeProfileFactory.HistoryColourFor(type)));

    /// <summary>Rules for the selected attempt, including its supported gauge types.</summary>
    private readonly BmsGameplayProfile gameplayProfile;

    /// <summary>Hardest-first gauge definitions and original seeds for this attempt.</summary>
    private BmsGaugeLayers gauges;

    /// <summary>Index of the final gauge, initially the hardest selected layer.</summary>
    private int endResultIndex;

    /// <summary>Layout family, defaulting to seven-key until the chart is bound.</summary>
    private BmsGaugeProfileFamily layoutProfileFamily = BmsGaugeProfileFamily.SevenKeys;

    /// <summary>Explicit course or replay family, or null to use the chart layout.</summary>
    internal BmsGaugeProfileFamily? ConfiguredProfileFamily { get; private set; }

    /// <summary>Effective family for both profile selection and chart-dependent recovery.</summary>
    private BmsGaugeProfileFamily effectiveProfileFamily => ConfiguredProfileFamily ?? layoutProfileFamily;

    /// <summary>Gauge determining the final outcome, or the hardest selected tier before completion.</summary>
    internal BmsGaugeType WorstGaugeType => (BmsGaugeType)gauges.Layers[endResultIndex].Type;

    /// <summary>Currently displayed gauge, initially Normal.</summary>
    internal BmsGaugeType GaugeType { get; private set; }

    /// <summary>Current display thresholds and bounds.</summary>
    internal BmsGaugeProfile GaugeProfile { get; private set; } = null!;

    /// <summary>Layer identities and their published values at the current stage boundary.</summary>
    internal BmsGaugeSnapshot Snapshot => new(gauges, CurrentState);

    internal BmsGaugeController(BindableDouble health, BmsGameplayProfile profile)
        : base(health)
    {
        gameplayProfile = profile;
        gauges = new BmsGaugeLayers([layerFor(BmsGaugeType.Normal)]);
        Reset();
    }

    internal override HealthConfiguration CreateConfiguration(BmsEngineChart compiled)
        => ((BmsGaugeHealth)compiled.Configuration.Health).WithLayers(gauges, effectiveProfileFamily);

    internal override void Apply(HealthState health)
    {
        // After depletion keep the last displayed gauge, not an unrelated default colour.
        if (health.ActiveLayerIndex is { } index)
        {
            var active = gauges.Layers[index];
            if (!ReferenceEquals(active.Profile, GaugeProfile) || (BmsGaugeType)active.Type != GaugeType)
            {
                GaugeType = (BmsGaugeType)active.Type;
                GaugeProfile = active.Profile;
                DisplayProfile.Value = BmsGaugeProfileFactory.CreateDisplay(GaugeType, GaugeProfile);
                Health.MaxValue = GaugeProfile.MaxHealth;
            }
        }

        base.Apply(health);
    }

    internal override GameplayHealthHistoryEvent CaptureHistory(double time, bool cleared)
    {
        var health = CurrentState;
        var layers = ImmutableArray.CreateBuilder<HealthHistoryLayer>(gauges.Layers.Length);
        for (var i = 0; i < gauges.Layers.Length; i++)
        {
            var layer = gauges.Layers[i];
            var state = health.Layers[i];
            var style = history_styles[layer.Type];
            layers.Add(new HealthHistoryLayer(style.Name, style.Colour, state.Value / layer.Profile.MaxHealth,
                state.HasFailed, layer.Profile.IsCleared(state)));
        }

        return new GameplayHealthHistoryEvent(time, health, layers.MoveToImmutable(), gauges.GetResultLayerIndex(health));
    }

    internal override void ApplyBeatmap(IBeatmap beatmap)
    {
        var family = BmsLayout.GetModes(((BmsBeatmap)beatmap).LayoutVariant).Gauge;
        if (family == layoutProfileFamily) return;

        layoutProfileFamily = family;
        if (ConfiguredProfileFamily == null)
        {
            gauges = new BmsGaugeLayers(gauges.Layers.Select(layer => layerFor((BmsGaugeType)layer.Type, layer.Seed)));
            Reset();
        }
    }

    internal void SetGaugeType(BmsGaugeType type, BmsGaugeProfileFamily? family = null, double? initialHealth = null)
    {
        if (!gameplayProfile.SupportsGauge(type)) return;

        ConfiguredProfileFamily = family;
        gauges = new BmsGaugeLayers([layerFor(type, initialHealth is { } value ? new HealthState(value, false) : null)]);
        Reset();
    }

    internal void SetGaugeTypes(IEnumerable<BmsGaugeType> types, BmsGaugeProfileFamily? profileFamilyOverride = null)
    {
        ConfiguredProfileFamily = profileFamilyOverride;
        gauges = new BmsGaugeLayers(types.Where(gameplayProfile.SupportsGauge).Select(type => layerFor(type)));
        Reset();
    }

    internal void SeedGauges(IEnumerable<BmsGaugeStateSnapshot> states, BmsGaugeProfileFamily? family = null)
    {
        ConfiguredProfileFamily = family;
        gauges = new BmsGaugeLayers(states.Select(state => layerFor(state.GaugeType, state.State)));
        Reset();
    }

    private BmsGaugeLayer layerFor(BmsGaugeType type, HealthState? seed = null)
        => new((BmsGauge)type, gameplayProfile.CreateGaugeProfile(type, effectiveProfileFamily), seed);

    internal override void ResolveEndResult() => endResultIndex = gauges.GetResultLayerIndex(CurrentState);

    internal override void Reset()
    {
        endResultIndex = 0;
        Apply(gauges.InitialState);
    }
}
