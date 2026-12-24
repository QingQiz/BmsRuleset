using System.Collections.Immutable;
using RhythmEngine.Core;
using RhythmEngine.Profiles.Common;

namespace RhythmEngine.Profiles.Bms;

/// <param name="Type">Gauge identity, independent of the index it occupies this attempt.</param>
/// <param name="Profile">Thresholds and deltas for the selected gauge family.</param>
/// <param name="Seed">Explicit starting fraction and failure latch, or null for the profile default.</param>
public readonly record struct BmsGaugeLayer(BmsGauge Type, BmsGaugeProfile Profile, HealthState? Seed = null)
{
    /// <summary>Starting health in 0..1 units. Explicit zero is not an omitted value.</summary>
    public HealthState InitialState
    {
        get
        {
            var value = Math.Clamp(Seed?.Value ?? Profile.InitialHealth, 0, Profile.MaxHealth);
            return new HealthState(value, Seed?.HasFailed == true || Profile.IsFailed(value));
        }
    }
}

/// <summary>Hardest-first gauge identities and seeds, shared by the session and its history.</summary>
public sealed class BmsGaugeLayers
{
    /// <summary>Ordered layer definitions. A repeated gauge uses its first supplied seed.</summary>
    public ImmutableArray<BmsGaugeLayer> Layers { get; }

    /// <summary>Combined initial health for this attempt, also used after replay resets.</summary>
    public HealthState InitialState { get; }

    public BmsGaugeLayers(IEnumerable<BmsGaugeLayer> layers)
    {
        Layers = [.. layers.DistinctBy(layer => layer.Type).OrderByDescending(layer => layer.Type)];
        if (Layers.IsEmpty)
            throw new ArgumentException("A gauge requires at least one layer.", nameof(layers));

        InitialState = BmsGaugeHealth.Combine([.. Layers.Select(layer => layer.InitialState)]);
    }

    /// <summary>Returns the hardest cleared layer, or the last layer when none cleared.</summary>
    public int GetResultLayerIndex(HealthState health) => FindClearedLayer(health) ?? Layers.Length - 1;

    internal int? FindClearedLayer(HealthState health)
    {
        for (var i = 0; i < Layers.Length; i++)
        {
            if (Layers[i].Profile.IsCleared(health.Layers[i]))
                return i;
        }
        return null;
    }

    /// <summary>Associates final values with their original identities, dropping failed layers for the next stage.</summary>
    public IEnumerable<(BmsGauge Type, HealthState State)> Survivors(HealthState health)
    {
        for (var i = 0; i < Layers.Length; i++)
        {
            if (!health.Layers[i].HasFailed)
                yield return (Layers[i].Type, health.Layers[i]);
        }
    }
}

/// <summary>Layered BMS gauges in 0..1 units. Changing the attempt's layers preserves chart mine damage.</summary>
public sealed record BmsGaugeHealth : HealthConfiguration
{
    /// <param name="Mines">Damage as a health fraction by engine note ID.</param>
    /// <param name="Total">Chart recovery in percentage points, or null for the selected gauge's default.</param>
    /// <param name="Count">Scoring opportunity count for the playable interval.</param>
    /// <param name="FullCount">Full-chart opportunity count for practice, or null outside practice.</param>
    private sealed record GaugeChart(ImmutableDictionary<int, double> Mines, double? Total, int Count, int? FullCount);

    /// <summary>Normalised inputs shared by all attempts on this chart.</summary>
    private readonly GaugeChart chart;

    /// <summary>Identity and initial state of each layer used by this configuration.</summary>
    public BmsGaugeLayers Gauges { get; }

    internal static BmsGaugeHealth Create(KeyChart source, BmsGaugeLayer layer, double? total, int count, BmsGaugeProfileFamily family, int? fullCount)
    {
        var mines = source.Notes.Where(note => note.Kind == KeyNoteKind.Mine).ToImmutableDictionary(note => note.Id, note => note.MineDamage / 100);
        return new BmsGaugeHealth(new GaugeChart(mines, total, count, fullCount), new BmsGaugeLayers([layer]), family);
    }

    public BmsGaugeHealth WithLayers(BmsGaugeLayers gauges, BmsGaugeProfileFamily family)
        => new(chart, gauges, family);

    // Rescaling TOTAL is exclusive to practice: even an equal numerator and denominator can change a threshold decision.
    private BmsGaugeHealth(GaugeChart chart, BmsGaugeLayers gauges, BmsGaugeProfileFamily family)
        : this(chart, gauges, [.. gauges.Layers.Select(layer => new BmsGaugeCalculator(layer.Profile, chart.Total, chart.Count, family, chart.FullCount))])
    {
    }

    private BmsGaugeHealth(GaugeChart chart, BmsGaugeLayers gauges, ImmutableArray<BmsGaugeCalculator> calculators)
        : base(gauges.InitialState, context =>
        {
            var judgement = context.Event;
            if (judgement.SuppressPenalty || judgement.Result == BmsResults.MINE_AVOIDED)
                return context.Health;

            if (judgement.Part != NoteParts.EMPTY && judgement.Part != NoteParts.BODY && judgement.Result != BmsResults.MINE_HIT
                && !context.Plan.OpportunitiesByPart.ContainsKey((judgement.NoteId, judgement.Part)))
                return context.Health;

            var type = judgement.Result switch
            {
                var id when id == BmsResults.SUSTAIN_GAIN => BmsResults.GREAT,
                var id when id == BmsResults.SUSTAIN_LOSS => BmsResults.BAD,
                _ => judgement.Result,
            };
            var layers = ImmutableArray.CreateBuilder<HealthState>(calculators.Length);
            for (var i = 0; i < calculators.Length; i++)
            {
                var layer = context.Health.Layers[i];
                if (layer.HasFailed)
                {
                    layers.Add(layer);
                    continue;
                }

                var calculator = calculators[i];
                var delta = judgement.Result == BmsResults.MINE_HIT
                    ? -chart.Mines[judgement.NoteId]
                    : calculator.GetDeltaFor(type, layer.Value) * (judgement.Part == NoteParts.BODY ? .5 : 1);
                var value = calculator.ApplyDelta(layer.Value, delta);
                layers.Add(new HealthState(value, calculator.Profile.IsFailed(value)));
            }

            return Combine(layers.MoveToImmutable());
        }, context => context.Health.HasFailed
            ? SessionOutcome.Failed
            : !context.Completed
                ? SessionOutcome.InProgress
                : gauges.FindClearedLayer(context.Health).HasValue
                    ? SessionOutcome.Cleared
                    : SessionOutcome.Failed)
    {
        this.chart = chart;
        Gauges = gauges;
    }

    public static HealthState Combine(ImmutableArray<HealthState> layers)
    {
        for (var i = 0; i < layers.Length; i++)
        {
            if (!layers[i].HasFailed)
                return new HealthState(layers[i].Value, false) { Layers = layers, ActiveLayerIndex = i };
        }

        return new HealthState(0, true) { Layers = layers };
    }
}
