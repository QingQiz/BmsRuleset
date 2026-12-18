#nullable enable
using osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement.Profiles;
using System.Linq;
using RhythmEngine.Core;
using RhythmEngine.Profiles.Bms;
using RhythmEngine.Profiles.Common;
using osu.Game.Beatmaps;
using osu.Game.Rulesets.BmsRuleset.Beatmaps;
using osu.Game.Rulesets.BmsRuleset.BmsParser;
using osu.Game.Rulesets.BmsRuleset.Beatmaps.Objects;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement.Framework;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Scoring;
using osu.Game.Rulesets.Scoring;
using EngineResult = RhythmEngine.Core.JudgementResult;
using JudgementResult = osu.Game.Rulesets.Judgements.JudgementResult;

namespace osu.Game.Rulesets.BmsRuleset.Tests;

/// <summary>Supplies authoritative reducer output to isolated framework processor tests.</summary>
internal static class BmsTestJudgements
{
    internal static double RateFor(BmsHitObject note, BmsJudgementModifiers modifiers = BmsJudgementModifiers.None)
        => BmsJudgementRules.For(BmsLayout.GetModes(note.Beatmap.LayoutVariant).Judgement, modifiers).ResolveRate(note.Beatmap.Rank, note.ExRank ?? note.Beatmap.ExRank);

    internal static BmsTimingDefinition GetTiming(BmsLayoutVariant layout, int column, int rank, bool tail,
                                                  BmsJudgementModifiers modifiers = BmsJudgementModifiers.None)
    {
        var rules = BmsJudgementRules.For(BmsLayout.GetModes(layout).Judgement, modifiers);
        return rules.GetProfile(rules.RateForRank(rank)).GetTiming(BmsLayout.IsScratchColumn(column, layout), tail);
    }

    internal static BmsTimingDefinition GetTiming(BmsLayoutVariant layout, int column, double judgementRate, bool tail,
                                                  BmsJudgementModifiers modifiers = BmsJudgementModifiers.None)
        => BmsJudgementRules.For(BmsLayout.GetModes(layout).Judgement, modifiers).GetProfile(judgementRate).GetTiming(BmsLayout.IsScratchColumn(column, layout), tail);

    internal static BmsTimingDefinition GetTiming(BmsHitObject note, bool tail, BmsJudgementModifiers modifiers = BmsJudgementModifiers.None)
        => GetTiming(note.Beatmap.LayoutVariant, note.Column, RateFor(note, modifiers), tail, modifiers);

    internal static BmsNote CreateEndpoint(BmsLongNote source, double time) => new()
    {
        StartTime = time,
        Column = source.Column,
        Beatmap = source.Beatmap,
        HitWindows = source.HitWindows,
    };

    private static BmsEngineChart healthChart(BmsHealthProcessor processor, BmsHitObject eventSource)
    {
        var source = (IBeatmap?)processor.Beatmap ?? (IBeatmap)eventSource.Beatmap;
        var beatmap = new BmsBeatmap
        {
            BeatmapInfo = source.BeatmapInfo,
            HitObjects = source.HitObjects.Count > 0 ? source.HitObjects.Cast<BmsHitObject>().ToList() : [eventSource],
        };
        beatmap.CopyBmsDataFrom((IBmsBeatmap)source);
        beatmap.PracticeFullGaugeOpportunities = (source as BmsBeatmap)?.PracticeFullGaugeOpportunities;
        foreach (var note in beatmap.HitObjects)
            note.Beatmap = beatmap;
        return new BmsEngineChart(beatmap, GameplayProfile.FromMods(processor.Mods));
    }

    internal static HitResult HitAt(this BmsTimingDefinition timing, double milliseconds)
    {
        var result = timing.Windows.ResultFor(Time.FromMilliseconds(milliseconds));
        return result == BmsResults.EMPTY_POOR ? HitResult.None : BmsGameplayProfile.INSTANCE.HitResultFor(result);
    }

    internal static bool EmptyPoorAt(this BmsTimingDefinition timing, double milliseconds)
        => timing.Windows.ResultFor(Time.FromMilliseconds(milliseconds)) == BmsResults.EMPTY_POOR;

    internal static bool PastDeadline(this BmsTimingDefinition timing, double milliseconds)
        => Time.FromMilliseconds(milliseconds) > timing.PassiveDeadline;

    internal static void ApplyTestResult(this BmsScoreProcessor processor, JudgementResult result)
    {
        var bms = (BmsJudgementResult)result;
        bms.EngineResult = scoreResult(processor, bms);
        processor.ApplyResult(bms);
    }

    internal static void ApplyTestResult(this BmsHealthProcessor processor, JudgementResult result)
    {
        var bms = (BmsJudgementResult)result;
        var (note, judgement) = describe(bms);
        var compiled = healthChart(processor, note);
        var health = processor.CreateEngineHealth(compiled);
        if (note is BmsLandmine)
            judgement = judgement with { NoteId = compiled.Ids[note] };
        var score = bms.EngineResult?.Score ?? new ScoreState();
        bms.EngineResult = new EngineResult(judgement, score,
            health.Reduce(new HealthContext(judgement, processor.CurrentHealth, score, chartFor(note).ScorePlan)));
        processor.ApplyResult(bms);
    }

    internal static void ApplyTestNonConsumingJudgement(this BmsScoreProcessor processor, HitResult result, double time, double expected, int column)
    {
        var note = new BmsNote { StartTime = expected, Column = column, Beatmap = (BmsBeatmap)processor.Beatmap.Value! };
        var judgement = new JudgementEvent(0, 0, column, NoteParts.EMPTY, BmsGameplayProfile.ResultIdFor(result),
            Time.FromMilliseconds(time), Time.FromMilliseconds(expected), Time.FromMilliseconds(time - expected));
        var configuration = processor.EngineChart.Configuration.Score;
        var state = configuration.Reduce(processor.EngineScore, new ScoreContext(judgement, null, chartFor(note).ScorePlan));
        processor.RegisterNonConsumingJudgement(result, expected, new BmsFrameContext(time, 1) { EngineResult = new EngineResult(judgement, state, new HealthState()) });
    }

    internal static void ApplyTestEmptyPoor(this BmsScoreProcessor processor, double time = 0)
        => processor.ApplyTestEmptyPoor(time, time, 0);

    internal static void ApplyTestEmptyPoor(this BmsScoreProcessor processor, double time, double expected, int column)
        => processor.ApplyTestNonConsumingJudgement(HitResult.Miss, time, expected, column);

    internal static void ApplyTestEmptyPoor(this BmsHealthProcessor processor)
        => processor.ApplyTestNonConsumingJudgement(HitResult.Miss);

    internal static void ApplyTestNonConsumingJudgement(this BmsHealthProcessor processor, HitResult result)
        => reduceHealth(processor, NoteParts.EMPTY, BmsGameplayProfile.ResultIdFor(result));

    internal static void ApplyTestBodyTick(this BmsHealthProcessor processor, bool holding)
        => reduceHealth(processor, NoteParts.BODY, holding ? BmsResults.SUSTAIN_GAIN : BmsResults.SUSTAIN_LOSS);

    internal static BmsLongNoteJudgementResult ApplyTestSyntheticEndpoint(
        this BmsScoreProcessor processor,
        BmsLongNoteEndpointResult endpoint, bool suppressPenalty = false)
    {
        var source = BmsTestJudgements.CreateEndpoint(endpoint.Source, endpoint.ExpectedTime);
        var result = new BmsLongNoteJudgementResult(source, source.CreateJudgement(), [endpoint])
        {
            Type = endpoint.Result,
            SuppressPenalty = suppressPenalty,
        };
        result.SetTiming(endpoint.ApplicationTime, endpoint.GameplayRate);
        return processor.ApplySyntheticLongNoteEndpoint(endpoint, suppressPenalty, scoreResult(processor, result));
    }

    private static EngineResult scoreResult(BmsScoreProcessor processor, BmsJudgementResult result)
    {
        var (note, judgement) = describe(result);
        var chart = chartFor(note);
        var configuration = processor.EngineChart.Configuration.Score;
        var opportunity = chart.ScorePlan.Opportunities.SingleOrDefault(o => o.Part == judgement.Part);
        var state = configuration.Reduce(processor.EngineScore, new ScoreContext(judgement, opportunity, chart.ScorePlan));
        return new EngineResult(judgement, state, default);
    }

    private static (BmsHitObject Note, JudgementEvent Event) describe(BmsJudgementResult result)
    {
        var endpoint = (result as BmsLongNoteJudgementResult)?.EndpointResults.LastOrDefault();
        var note = endpoint?.Source ?? (BmsHitObject)result.HitObject;
        var part = note is BmsLandmine ? NoteParts.MINE
            : endpoint is { } e ? e.Kind == BmsLongNoteEndpointKind.Head ? NoteParts.HEAD : NoteParts.TAIL
            : NoteParts.TAP;
        // Isolated processor fixtures may supply a note before assigning its containing beatmap.
        // ReSharper disable once NullCoalescingConditionIsAlwaysNotNullAccordingToAPIContract
        note.Beatmap ??= new BmsBeatmap { LayoutVariant = BmsLayoutVariant.Bms5K, HitObjects = { note } };
        var judgement = new JudgementEvent(0, 0, note.Column, part,
            note is BmsLandmine ? BmsResults.MINE_HIT : BmsGameplayProfile.ResultIdFor(result.Type),
            Time.FromMilliseconds(result.EventTime), Time.FromMilliseconds(note.StartTime), Time.FromMilliseconds(result.TimeOffset))
        {
            SuppressPenalty = result.SuppressPenalty,
        };
        return (note, judgement);
    }

    private static Chart chartFor(BmsHitObject note)
    {
        var beatmap = new BmsBeatmap();
        beatmap.CopyBmsDataFrom(note.Beatmap);
        var clone = note.CloneForConversion();
        clone.Beatmap = beatmap;
        beatmap.HitObjects.Add(clone);
        return new BmsEngineChart(beatmap).Chart;
    }

    private static void reduceHealth(BmsHealthProcessor processor, PartId part, ResultId result)
    {
        var beatmap = new BmsBeatmap { LayoutVariant = BmsLayoutVariant.Bms5K, LockedLongNoteMode = BmsLongNoteMode.HellChargeNote };
        BmsHitObject note = part == NoteParts.BODY ? new BmsLongNote { Kind = KeyNoteKind.SustainHold, Duration = 1000 } : new BmsNote();
        note.Beatmap = beatmap;
        beatmap.HitObjects.Add(note);
        var compiled = healthChart(processor, note);
        var health = processor.CreateEngineHealth(compiled);
        var judgement = new JudgementEvent(0, 0, 0, part == NoteParts.EMPTY && result != BmsResults.EMPTY_POOR ? NoteParts.TAP : part, result, 200001, 0, null);
        processor.ApplyEngineTick(new EngineResult(judgement, new ScoreState(), health.Reduce(new HealthContext(judgement, processor.CurrentHealth, new ScoreState(), chartFor(note).ScorePlan))));
    }
}
