using System.Collections.Generic;
using System.Linq;
using osu.Game.Rulesets.BmsRuleset.Beatmaps.Objects;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Scoring;

namespace osu.Game.Rulesets.BmsRuleset.Gameplay.Scoring.Events;

internal static class BmsJudgementEventProjection
{
    internal static (List<HitEvent> Timing, List<HitEvent> Scoring) Project(IReadOnlyList<BmsJudgementEvent> judgements, double timeOrigin)
    {
        var scoring = new List<HitEvent>(judgements.Count);
        var observations = new List<(BmsJudgementSource Source, BmsTimingObservation Observation)>(judgements.Count);
        HitObject? lastHitObject = null;

        foreach (var judgement in judgements)
        {
            if (judgement.SuppressPenalty)
                continue;

            var source = judgement.Source with { StartTime = judgement.Source.StartTime - timeOrigin };
            foreach (var item in judgement.TimingObservations)
            {
                observations.Add((source, item with
                {
                    ExpectedTime = item.ExpectedTime - timeOrigin,
                    ActualTime = item.ActualTime - timeOrigin,
                }));
            }

            // A combined hold has multiple timing samples but only the final observation settles its score.
            var observation = observations[^1].Observation;
            var hitObject = createScoringHitObject(source, observation);

            // The projected object's timeline anchor is independent of the profile's timing error.
            var hitEvent = new HitEvent(
                observation.TimeOffset,
                observation.GameplayRate,
                judgement.Result,
                hitObject,
                lastHitObject,
                null);

            scoring.Add(hitEvent);
            lastHitObject = hitEvent.HitObject;
        }

        // Sort only after translation: subtraction can round distinct times to the same value.
        var timing = new List<HitEvent>(observations.Count);
        lastHitObject = null;
        foreach (var (source, observation) in observations.OrderBy(item => item.Observation.ActualTime))
        {
            var hitEvent = CreateTimingHitEvent(observation, CreateTimingHitObject(source, observation), lastHitObject);
            timing.Add(hitEvent);
            lastHitObject = hitEvent.HitObject;
        }

        return (timing, scoring);
    }

    internal static HitEvent CreateTimingHitEvent(BmsTimingObservation observation, HitObject hitObject, HitObject? lastHitObject)
        => new(
            observation.TimeOffset,
            observation.GameplayRate,
            observation.Result,
            hitObject,
            lastHitObject,
            null
        );

    private static HitObject createScoringHitObject(BmsJudgementSource source, BmsTimingObservation observation)
    {
        if (source.Kind == BmsJudgementSourceKind.NonConsumingHit
            || (source.Kind == BmsJudgementSourceKind.LongNote && observation.Kind == BmsTimingObservationKind.LongNoteHead))
            return CreateTimingNote(source.Column, observation.ExpectedTime);

        return createHitObject(source);
    }

    internal static HitObject CreateTimingHitObject(BmsJudgementSource source, BmsTimingObservation observation)
    {
        // Independently scored endpoints have a note-shaped source, so the observation owns endpoint identity.
        return observation.Kind switch
        {
            BmsTimingObservationKind.LongNoteTail => CreateTimingNote(source.Column, observation.ExpectedTime, isTail: true),
            BmsTimingObservationKind.LongNoteHead => CreateTimingNote(source.Column, observation.ExpectedTime),
            _ when source.Kind == BmsJudgementSourceKind.NonConsumingHit => CreateTimingNote(source.Column, observation.ExpectedTime),
            _ => createHitObject(source),
        };
    }

    private static HitObject createHitObject(BmsJudgementSource source)
    {
        HitObject hitObject = source.Kind switch
        {
            BmsJudgementSourceKind.LongNote => new BmsLongNote { Duration = source.Duration },
            BmsJudgementSourceKind.Landmine => new BmsLandmine { LandmineDamagePercent = source.LandmineDamagePercent },
            BmsJudgementSourceKind.Note => new BmsNote(),
            _ => new HitObject(),
        };

        hitObject.StartTime = source.StartTime;

        if (hitObject is BmsHitObject bms)
            bms.Column = source.Column;

        return hitObject;
    }

    internal static BmsNote CreateTimingNote(int column, double time, bool isTail = false)
    {
        var note = isTail ? new BmsLongNoteTailHitObject() : new BmsNote();
        note.StartTime = time;
        note.Column = column;
        return note;
    }
}

internal sealed class BmsLongNoteTailHitObject : BmsNote;
