using System.Collections.Generic;
using System.Linq;
using RhythmEngine.Core;
using RhythmEngine.Profiles.Bms;

namespace osu.Game.Rulesets.BmsRuleset.Gameplay.Scoring.Gauge;

/// <param name="GaugeType">Gauge identity in mod and score settings.</param>
/// <param name="Health">Remaining health as a fraction of a full gauge.</param>
/// <param name="Failed">Whether this gauge has already failed.</param>
public sealed record BmsGaugeStateSnapshot(BmsGaugeType GaugeType, double Health, bool Failed)
{
    /// <summary>Engine seed for this gauge, including its failure latch.</summary>
    internal HealthState State => new(Health, Failed);
}

/// <param name="Gauges">Ordered definitions captured with the attempt, not inferred from current mods.</param>
/// <param name="Health">Published health at the snapshot boundary.</param>
internal sealed record BmsGaugeSnapshot(BmsGaugeLayers Gauges, HealthState Health)
{
    internal static BmsGaugeSnapshot? Capture(HealthConfiguration configuration, HealthState state)
        => configuration is BmsGaugeHealth layered ? new BmsGaugeSnapshot(layered.Gauges, state) : null;

    /// <summary>Values eligible for inheritance by the next stage, hardest first.</summary>
    internal IEnumerable<BmsGaugeStateSnapshot> Survivors => Gauges.Survivors(Health)
        .Select(pair => new BmsGaugeStateSnapshot((BmsGaugeType)pair.Type, pair.State.Value, false));
}
