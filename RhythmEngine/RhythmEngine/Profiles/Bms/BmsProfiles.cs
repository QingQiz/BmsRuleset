using System.Collections.Immutable;
using RhythmEngine.Core;
using RhythmEngine.Profiles.Common;
using RhythmEngine.Profiles.Patterns;

namespace RhythmEngine.Profiles.Bms;

public static partial class BmsProfiles
{
    /// <summary>Identity and provenance shared by charts compiled with this preset.</summary>
    private static readonly ProfileDescriptor descriptor = new("beatoraja-7key-v1", "9cddf911113e74da87458344bb85a4ea45431d0b", EvidenceLevel.PublicSource,
        ["https://github.com/exch-bms2/beatoraja/tree/9cddf911113e74da87458344bb85a4ea45431d0b/src/bms/player/beatoraja/play"],
        ["Seven-key judgement and gauge rules; five-key and PMS tables are separate modes and are not selected implicitly."]);

    /// <summary>The arbitration priority for empty POOR candidates, below active holds and playable notes.</summary>
    private const int empty_poor_priority = 2;

    /// <summary>Base score, accuracy and combo changes by scoring judgement.</summary>
    private static readonly ImmutableDictionary<ResultId, ResultValue> values = ProfileSupport.Values(
        (BmsResults.PGREAT, 2, 2, ComboChange.Increment), (BmsResults.GREAT, 1, 1, ComboChange.Increment),
        (BmsResults.GOOD, 0, 0, ComboChange.Increment), (BmsResults.BAD, 0, 0, ComboChange.Reset), (BmsResults.POOR, 0, 0, ComboChange.Reset));

    /// <summary>Timing results that leave the note pending under the standard policy.</summary>
    private static readonly ImmutableHashSet<ResultId> empty_poor_results = [BmsResults.EMPTY_POOR];
    /// <summary>Timing results that leave the note pending when the PMS non-consuming BAD policy is active.</summary>
    private static readonly ImmutableHashSet<ResultId> non_consuming_results = [BmsResults.EMPTY_POOR, BmsResults.BAD];
    /// <summary>The BAD-only result set for eligible release deferral and immediate tail settlement on a BAD head.</summary>
    private static readonly ImmutableHashSet<ResultId> bad_results = [BmsResults.BAD];
    /// <summary>Successful timing grades that remain eligible after a mistake and sustain held feedback and body balance after early tail settlement.</summary>
    private static readonly ImmutableHashSet<ResultId> recovery_results = [BmsResults.PGREAT, BmsResults.GREAT, BmsResults.GOOD];

    public static CompiledProfile CreateBeatoraja(KeyChart source, BmsOptions? options = null)
    {
        options ??= new BmsOptions();
        ProfileSupport.RequireRange(options.Total, double.Epsilon, double.MaxValue, nameof(options.Total));
        if (options.Rank is < BmsRank.VeryHard or > BmsRank.VeryEasy || !Enum.IsDefined(options.Gauge) || !Enum.IsDefined(options.Selection))
            throw new ArgumentOutOfRangeException(nameof(options));

        var compiled = compileBeatoraja(source, options.Rank);
        var score = new ScoreConfiguration(new ScoreState(), (state, context) => ProfileSupport.Accumulate(state, context, values),
            plan => plan.MaximumAccuracy);

        return new CompiledProfile(compiled, new SessionConfiguration(descriptor.Id, score, createHealth(source, compiled.ScorePlan, options),
            context => SelectCandidates(context, compiled, options.Selection))
        {
            KeySounds = KeySoundPolicies.Beatoraja(compiled),
            Autoplay = static (chart, times) => Autoplay.PlanInSourceOrder(chart, times, static rule => rule),
        }, descriptor) { HoldPresentation = BeatorajaHoldPresentation };
    }

    private static Chart compileBeatoraja(KeyChart source, BmsRank rank)
    {
        var rules = BmsJudgementRules.For(BmsJudgementMode.SevenKey);
        var timing = rules.GetProfile(rules.RateForRank((int)rank));
        // This standalone preset orders passive judgements before simultaneous input; the osu! host supplies its own ordering.
        var noteRules = new Dictionary<(KeyNoteKind, bool), INoteRule>();
        return source.Compile(note =>
        {
            var key = (note.Kind, note.Directional);
            if (!noteRules.TryGetValue(key, out var rule))
            {
                var head = timing.GetTiming(note.Directional, false).Windows;
                var tail = timing.GetTiming(note.Directional, true).Windows;
                noteRules.Add(key, rule = CreateRule(note, head, tail, new BmsRuleOptions()));
            }
            return rule;
        }, note => CreateScoringOpportunities(note.Id, note.Kind));
    }

    private static InputCandidate? selectCandidate(ImmutableArray<InputCandidate> candidates, BmsSelection selection, Chart chart)
    {
        InputCandidate? selected = null;

        foreach (var candidate in candidates.Where(c => !c.Shared).OrderBy(c => c.StartTime).ThenBy(c => c.NoteIndex))
        {
            if (candidate.Priority == 0)
                return candidate;

            if (selected is not { } current)
            {
                selected = candidate;
                continue;
            }

            // A playable note takes precedence over an empty POOR target, including a previously judged note.
            if (candidate.Priority == empty_poor_priority)
            {
                if (current.Priority == empty_poor_priority && Math.Abs(candidate.Offset) < Math.Abs(current.Offset))
                    selected = candidate;

                continue;
            }

            if (current.Priority == empty_poor_priority)
            {
                selected = candidate;
                continue;
            }

            if (selection == BmsSelection.Nearest)
            {
                if (Math.Abs(candidate.Offset) < Math.Abs(current.Offset))
                    selected = candidate;

                continue;
            }

            if (selection is not (BmsSelection.Combo or BmsSelection.Score))
                continue;

            var boundary = selection == BmsSelection.Combo ? BmsResults.GOOD : BmsResults.GREAT;
            var currentWindow = headWindows(current).Entries.FirstOrDefault(w => w.Result == boundary);
            var candidateWindow = headWindows(candidate).Entries.FirstOrDefault(w => w.Result == boundary);
            // The original policy walks notes in time order and can replace one late BAD with another.
            if (current.Offset > currentWindow.Late && candidate.Offset >= candidateWindow.Early)
                selected = candidate;
        }

        return selected;

        TimingWindows headWindows(InputCandidate candidate)
        {
            var rule = chart.Notes[candidate.NoteIndex].Rule;
            return rule is TapRule tap ? tap.Configuration.Windows : ((HoldRule)rule).Configuration.HeadWindows;
        }
    }

    public static INoteRule CreateRule(KeyNote note, TimingWindows? windows, TimingWindows? tailWindows, BmsRuleOptions options)
    {
        if (note.Kind == KeyNoteKind.Mine)
            return new MineRule(0, 0, BmsResults.MINE_HIT, BmsResults.MINE_AVOIDED, options.MineOrder, acceptsInput: false);

        ArgumentNullException.ThrowIfNull(windows);
        var empty = windows.Entries.FirstOrDefault(w => w.Result == BmsResults.EMPTY_POOR);
        var headDeadline = options.HeadDeadline ?? windows.Entries.Single(w => w.Result == BmsResults.BAD).Late;
        var ghosts = !options.NonConsumingBad && empty.Result != null ? new TimingWindows([empty]) : null;
        var nonResolving = options.NonConsumingBad ? non_consuming_results : empty_poor_results;

        if (note.Kind == KeyNoteKind.Tap)
        {
            return new TapRule(new TapConfiguration(windows, headDeadline, BmsResults.POOR,
                NonResolvingResults: nonResolving, ResolvedWindows: ghosts, CandidatePriority: candidatePriority,
                SuppressRepeatedMistakes: options.NonConsumingBad, RecoveringResults: recovery_results, PassiveOrder: options.PassiveOrder));
        }

        if (note.Kind is not (KeyNoteKind.Hold or KeyNoteKind.ReleaseHold or KeyNoteKind.SustainHold))
            throw ProfileSupport.Unsupported("BMS", note.Kind);

        ArgumentNullException.ThrowIfNull(tailWindows);
        var aggregate = note.Kind == KeyNoteKind.Hold;
        var config = new HoldConfiguration(windows, tailWindows, headDeadline, options.TailDeadline ?? tailWindows.Entries[^1].Late,
            BmsResults.POOR, BmsResults.PGREAT, aggregate ? BmsResults.BAD : BmsResults.POOR,
            aggregate ? HoldEndMode.ReleaseOrAutomatic : HoldEndMode.Release, HoldDropMode.Resolve,
            evaluation =>
            {
                var result = evaluation.TailResult;
                var offset = evaluation.TailOffset;

                if (evaluation.Resolution is HoldResolution.Timeout or HoldResolution.MissedHead)
                    result = BmsResults.POOR;
                else if (aggregate)
                {
                    result = evaluation.Resolution is HoldResolution.Automatic or HoldResolution.Head ? evaluation.HeadResult
                        : evaluation.Resolution == HoldResolution.Drop ? BmsResults.BAD
                        : windows.RankOf(evaluation.HeadResult) >= tailWindows.RankOf(evaluation.TailResult) ? evaluation.HeadResult : evaluation.TailResult;
                    if (evaluation.Resolution == HoldResolution.Automatic || Math.Abs(evaluation.HeadOffset ?? 0) > Math.Abs(offset ?? 0))
                        offset = evaluation.HeadOffset;
                }

                return new NoteEmission(NoteParts.TAIL, result, aggregate ? evaluation.Note.StartTime : evaluation.Note.EndTime, offset);
            })
        {
            NonResolvingHeadResults = nonResolving,
            TerminalHeadResults = options.ImmediateBadHead ? bad_results : ImmutableHashSet<ResultId>.Empty,
            TailOnOppositeControl = note.Directional && !aggregate,
            ReleaseByOwner = note.Directional,
            CandidatePriority = candidatePriority,
            ResolvedHeadWindows = ghosts,
            ReleaseGrace = options.ReleaseGrace,
            DeferredReleaseResults = bad_results,
            SuppressRepeatedMistakes = options.NonConsumingBad,
            SuppressMissedHeadPenalty = aggregate,
            RecoveringHeadResults = recovery_results,
            AutomaticEndOffset = 1,
            AutomaticTailUsesHeadOffset = aggregate,
            PassiveOrder = options.PassiveOrder,
            Balance = note.Kind == KeyNoteKind.SustainHold
                ? new HoldBalance(Time.FromMilliseconds(200), BmsResults.SUSTAIN_GAIN, BmsResults.SUSTAIN_LOSS, recovery_results)
                : null,
        };
        return new HoldRule(config);
    }

    public static ImmutableArray<ScoringOpportunity> CreateScoringOpportunities(int noteId, KeyNoteKind kind) => kind switch
    {
        KeyNoteKind.Mine => [],
        KeyNoteKind.Tap => [new ScoringOpportunity(noteId, NoteParts.TAP, 2)],
        KeyNoteKind.Hold => [new ScoringOpportunity(noteId, NoteParts.TAIL, 2)],
        KeyNoteKind.ReleaseHold or KeyNoteKind.SustainHold =>
            [new ScoringOpportunity(noteId, NoteParts.HEAD, 2), new ScoringOpportunity(noteId, NoteParts.TAIL, 2)],
        _ => throw ProfileSupport.Unsupported("BMS scoring", kind),
    };

    private static int candidatePriority(ResultId result) => result == BmsResults.EMPTY_POOR ? empty_poor_priority : 1;

    private static HealthConfiguration createHealth(KeyChart source, ScorePlan plan, BmsOptions options)
    {
        var count = plan.Opportunities.Length;
        var profile = BmsGaugeProfiles.Create(options.Gauge, BmsGaugeProfileFamily.SevenKeys);
        var normal = profile.Algorithm == BmsGaugeAlgorithm.Total;
        var deltas = new[] { profile.PerfectGain, profile.GreatGain, profile.GoodGain, profile.BadDelta, profile.PoorDelta, profile.EmptyPoorDelta }
            .Select(value => normal && value > 0 ? value : value * 100).ToArray();

        // GrooveGauge freezes float coefficients after applying its chart-wide modifier.
        for (var i = 0; i < deltas.Length; i++)
        {
            var increment = (float)deltas[i];

            if (increment > 0)
            {
                if (normal)
                    increment = count == 0 ? 0 : (float)(increment * options.Total / count);
                else if (options.Gauge is BmsGauge.Hard or BmsGauge.ExHard)
                {
                    var pgreat = (float)Math.Clamp(count == 0 ? 0 : (2 * options.Total - 320) / count, 0, 0.15f);
                    increment *= pgreat / 0.15f;
                }
            }

            deltas[i] = increment;
        }

        var mineDamage = source.Notes.Where(n => n.Kind == KeyNoteKind.Mine).ToImmutableDictionary(n => n.Id, n => n.MineDamage);
        return HealthRules.LatchedGauge(profile.MinHealth * 100, profile.MaxHealth * 100, profile.InitialHealth * 100, context =>
        {
            if (context.Health.HasFailed)
                return 0;

            var result = context.Event.Result;

            if (result == BmsResults.MINE_HIT)
            {
                return (float)context.Health.Value - (float)mineDamage[context.Event.NoteId] - context.Health.Value;
            }

            if (result == BmsResults.MINE_AVOIDED || (context.Event.Part != NoteParts.EMPTY && context.Event.Part != NoteParts.BODY
                                                                                            && !plan.OpportunitiesByPart.ContainsKey((context.Event.NoteId, context.Event.Part))))
                return 0;

            var index = result switch
            {
                var id when id == BmsResults.PGREAT => 0,
                var id when id == BmsResults.GREAT => 1,
                var id when id == BmsResults.GOOD => 2,
                var id when id == BmsResults.BAD => 3,
                var id when id == BmsResults.POOR => 4,
                var id when id == BmsResults.EMPTY_POOR => 5,
                var id when id == BmsResults.SUSTAIN_GAIN => 1,
                var id when id == BmsResults.SUSTAIN_LOSS => 3,
                _ => throw new InvalidOperationException($"Undefined gauge result {result}."),
            };
            var delta = (float)deltas[index] * (context.Event.Part == NoteParts.BODY ? 0.5f : 1);

            if (delta < 0)
            {
                foreach (var rule in profile.GutsRules)
                {
                    if (context.Health.Value >= rule.HealthThreshold * 100)
                        continue;

                    delta *= (float)rule.DamageMultiplier;
                    break;
                }
            }

            return (float)context.Health.Value + delta - context.Health.Value;
        }, value => !normal && value <= 0, value => value >= profile.ClearThreshold * 100 && value > 0);
    }
}
