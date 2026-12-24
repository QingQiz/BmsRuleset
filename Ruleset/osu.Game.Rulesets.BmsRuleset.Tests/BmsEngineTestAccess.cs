#nullable enable
using osu.Game.Rulesets.BmsRuleset.Beatmaps;
using osu.Game.Rulesets.BmsRuleset.Beatmaps.Objects;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement.Profiles;
using osu.Game.Rulesets.BmsRuleset.Tests.Normal.Gameplay.Judgement;
using osu.Game.Rulesets.Scoring;
using RhythmEngine.Core;

namespace osu.Game.Rulesets.BmsRuleset.Tests;

internal static class BmsEngineTestAccess
{
    internal static void QueueInput(this BmsJudgementEngine engine, double time, int column, bool down, bool reverseScratch)
        => engine.QueueInput(new InputEvent(Time.FromMilliseconds(time), column, down, reverseScratch ? 1 : 0));

    internal static BmsJudgementEngine CreateEngine(BmsBeatmap beatmap, IBmsJudgementOutput output, GameplayProfile? profile = null)
        => new(new BmsEngineChart(beatmap, profile), _ => output);

    internal static BmsLongNoteState GetLongNoteState(this BmsJudgementEngine engine, BmsLongNote note)
        => BmsLongNoteState.From(note, engine.GetNote(note), engine.CurrentTime, engine.Compiled.Profile);
}

internal readonly record struct BmsMainResultState(HitResult Type, double TimeOffset)
{
    internal bool HasResult => Type != HitResult.None;
}
