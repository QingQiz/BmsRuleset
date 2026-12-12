using RhythmEngine.Core;
using RhythmEngine.Hosting;
using RhythmEngine.Profiles.Bms;
using System.Collections.Generic;
using System.Linq;
using osu.Framework.Bindables;
using osu.Game.Rulesets.BmsRuleset.Beatmaps;
using osu.Game.Rulesets.BmsRuleset.BmsParser;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Course;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement.Profiles;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Scoring.Gauge;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Scoring;

namespace osu.Game.Rulesets.BmsRuleset.Tests;

internal static class BmsTestHealth
{
    internal static GameplayHealthHistoryEvent History(double time, IReadOnlyList<BmsGaugeStateSnapshot> states)
        => seededGauge(states).CaptureHistory(time, false);

    internal static HealthState ToState(IReadOnlyList<BmsGaugeStateSnapshot> states)
        => BmsGaugeHealth.Combine([.. states.Select(state => state.State)]);

    internal static BmsGaugeSnapshot CourseSnapshot(IReadOnlyList<BmsGaugeStateSnapshot> states) => seededGauge(states).Snapshot;

    private static BmsGaugeController seededGauge(IReadOnlyList<BmsGaugeStateSnapshot> states)
    {
        var model = new BmsGaugeController(new BindableDouble(), BmsGameplayProfile.INSTANCE);
        model.SeedGauges(states);
        return model;
    }

    extension(BmsGaugeController controller)
    {
        /// <summary>All current layers, including failed gauges, for history and replay assertions.</summary>
        internal IReadOnlyList<BmsGaugeStateSnapshot> CurrentGaugeStates => controller.Snapshot.States;
    }

    extension(BmsGaugeSnapshot snapshot)
    {
        /// <summary>Per-gauge values in the engine's published order.</summary>
        internal IReadOnlyList<BmsGaugeStateSnapshot> States => snapshot.Gauges.Layers.Select((layer, index) =>
            new BmsGaugeStateSnapshot((BmsGaugeType)layer.Type, snapshot.Health.Layers[index].Value, snapshot.Health.Layers[index].HasFailed)).ToArray();
    }

    internal static IReadOnlyList<BmsGaugeStateSnapshot> CourseGauges(this BmsCourseSession session)
        => session.CurrentHealth?.States ?? [];

    internal static BmsGaugeController Gauge(this BmsHealthProcessor health) => (BmsGaugeController)health.Model;

    internal static bool EvaluateTestClear(this BmsHealthProcessor health)
    {
        // A chart with no scoring opportunities can complete immediately with the supplied gauge seed.
        var compiled = new BmsEngineChart(new BmsBeatmap { LayoutVariant = BmsLayoutVariant.Bme7K });
        var configuration = health.Model.CreateConfiguration(compiled) with { InitialState = health.CurrentHealth };
        var session = new GameplaySession(compiled.Chart, compiled.Configuration with { Health = configuration });
        health.ApplyEngineState(session.AdvanceFrame(0));
        return health.HasPassedAtEnd();
    }
}
