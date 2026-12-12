using System.Collections.Immutable;
using RhythmEngine.Core;
using RhythmEngine.Profiles.Common;
using RhythmEngine.Profiles.Patterns;

namespace RhythmEngine.Profiles.Bms;

public static class Lr2Beta3Profile
{
    /// <summary>Identity and provenance shared by charts compiled with this preset.</summary>
    private static readonly ProfileDescriptor descriptor = new("lr2-beta3-100201", "LR2body-a46ef15343e4", EvidenceLevel.StaticBinary,
        ["https://www.mediafire.com/file/96m0wbp0aw343pu/LR2_100201.zip/file", "https://archive.org/details/lr2beta3"],
        [
            "Pins the unmodified beta3 100201 executable. Normal integer-millisecond key play, LN and four standard gauges.",
            "The compiler uses integer-millisecond chart times and expects normalized positive TOTAL. PMS, dynamic RANK events, judge mods, course gauges and client frame/audio scheduling are outside this preset.",
        ]);

    /// <summary>The size of one LR2 judgement clock tick in microseconds.</summary>
    private const long clock_tick = 1000;

    /// <summary>The gameplay variant retains the original clock but uses normalised, inheritable gauges.</summary>
    private static readonly ProfileDescriptor gameplay_descriptor = descriptor with
    {
        Evidence = EvidenceLevel.GameplayVariant,
        Limitations = ["LR2 beta3 timing with layered 0..1 health and an unquantised chart end."],
    };

    public static CompiledProfile Create(KeyChart source, Lr2Beta3Options? options = null)
    {
        options ??= new Lr2Beta3Options();
        if (options.Rank is < BmsRank.VeryHard or > BmsRank.Easy || !Enum.IsDefined(options.Gauge) || options.Total <= 0)
            throw new ArgumentOutOfRangeException(nameof(options));

        var calculator = new BmsGaugeCalculator(CreateGaugeProfile(options.Gauge), options.Total, source.Notes.Length);
        return compile(source, options.Rank, descriptor, createHealth(calculator), null);
    }

    /// <summary>Uses the original integer clock with a normalised default gauge and the source chart's exact end.</summary>
    public static CompiledProfile CompileGameplay(KeyChart source, BmsRank rank, int total, BmsGaugeProfileFamily family, int? fullGaugeOpportunities)
    {
        if (total <= 0) throw new ArgumentOutOfRangeException(nameof(total));

        var layer = new BmsGaugeLayer(BmsGauge.Normal, CreateGaugeProfile(Lr2Beta3Gauge.Normal));
        var health = BmsGaugeHealth.Create(source, layer, total, source.Notes.Length, family, fullGaugeOpportunities);
        return compile(source, rank, gameplay_descriptor, health, ProfileSupport.CompleteAfter(source.EndTime));
    }

    private static CompiledProfile compile(KeyChart source, BmsRank rank, ProfileDescriptor profile, HealthConfiguration health,
                                           Func<SessionCompletionContext, bool>? isComplete)
    {
        var tap = new Lr2Beta3NoteRule(GetTiming(rank, false));
        var hold = new Lr2Beta3NoteRule(GetTiming(rank, true));
        var chart = new Chart(source.LaneCount, source.Notes.Select(note =>
        {
            if (note.Kind is not (KeyNoteKind.Tap or KeyNoteKind.Hold))
                throw ProfileSupport.Unsupported("LR2 beta3 100201", note.Kind);
            if (note.EndTime < note.StartTime)
                throw new ArgumentException("LR2 notes require ordered chart endpoints.", nameof(source));

            var start = Math.Max(0, QuantizeTime(note.StartTime));
            var isHold = note.Kind == KeyNoteKind.Hold;
            // A hold whose endpoints collapse onto the same tick still needs a distinct tail.
            var end = isHold ? Math.Max(checked(start + clock_tick), QuantizeTime(note.EndTime)) : start;
            return new ChartNote(note.Id, note.Lane, start, end, isHold ? hold : tap);
        }), source.ScoringOpportunities(note => BmsProfiles.CreateScoringOpportunities(note.Id, note.Kind)));
        return new CompiledProfile(chart, new SessionConfiguration(profile.Id, BmsProfiles.CreateScore(BmsProfiles.Results), health, context =>
        {
            if (context.Candidates.Length <= 1)
                return context.Candidates;

            var active = context.Candidates.Where(c => c.Priority == 0).OrderBy(c => c.StartTime).ThenBy(c => c.NoteIndex).Take(1).ToImmutableArray();
            if (!active.IsEmpty)
                return active;

            var shared = context.Candidates.Where(c => c.Shared).OrderBy(c => c.StartTime).ThenBy(c => c.NoteIndex).ToImmutableArray();
            return
            [
                .. shared, .. context.Candidates.Where(c => !c.Shared && (shared.IsEmpty || Math.Abs(c.Offset) <= 200_000))
                    .OrderBy(c => c.Priority).ThenBy(c => c.StartTime).ThenBy(c => c.NoteIndex).Take(1),
            ];
        }, isComplete)
        {
            KeySounds = KeySoundPolicies.Lr2,
            Autoplay = static (compiled, _) => Autoplay.PlanByLane(compiled, Autoplay.JudgementTimes,
                static note => note.EndTime > note.StartTime, static (_, tail, _) => tail),
        }, profile)
        {
            Results = BmsProfiles.Results,
            HoldPresentation = BmsProfiles.Lr2HoldPresentation,
            SettleHold = BmsProfiles.SettleLongNote,
            EventKind = BmsProfiles.EventKind,
        };
    }

    internal static long QuantizeTime(long time) => time / clock_tick * clock_tick;

    public static NoteTiming GetTiming(BmsRank rank, bool hold)
    {
        var (perfect, great, good) = rank switch
        {
            BmsRank.VeryHard => (8_000L, 24_000L, 40_000L), BmsRank.Hard => (15_000L, 30_000L, 60_000L),
            BmsRank.Normal => (18_000L, 40_000L, 100_000L), BmsRank.Easy => (21_000L, 60_000L, 120_000L),
            _ => throw new ArgumentOutOfRangeException(nameof(rank)),
        };
        var head = new TimingWindows([
            new(BmsResults.PGREAT, -perfect, perfect), new(BmsResults.GREAT, -great, great), new(BmsResults.GOOD, -good, good),
            new(BmsResults.BAD, -200_000, 200_000), new(BmsResults.EMPTY_POOR, -1_000_000, -200_000, IncludeEarly: false, IncludeLate: false),
        ]);
        var tail = hold ? new TimingWindows([new(BmsResults.PGREAT, -good, 0)]) : null;
        return new NoteTiming(head, hold ? good + 999 : 200_999, [BmsResults.EMPTY_POOR], hold ? 1000 : 0, TailWindows: tail);
    }

    public static BmsGaugeProfile CreateGaugeProfile(Lr2Beta3Gauge gauge) => gauge switch
    {
        Lr2Beta3Gauge.Normal => new(BmsGaugeAlgorithm.Total, 0.2, 1, 0.8, 1, 1, 0.5, -0.04, -0.06, -0.02, []),
        Lr2Beta3Gauge.Easy => new(BmsGaugeAlgorithm.Total, 0.2, 1, 0.8, 1.2, 1.2, 0.6, -0.032, -0.048, -0.016, []),
        // The native guts comparison uses the displayed health, rounded down in steps of 2%.
        Lr2Beta3Gauge.Hard => new(BmsGaugeAlgorithm.ModifyDamage, 1, 1, 0, 0.001, 0.001, 0.0005, -0.06, -0.10, -0.02, [new(0.32, 0.6)])
        {
            FailureThreshold = 0.02,
            DamageScale = (total, count) => Math.Max(noteDamage(count), 10.0 / Math.Max(1, (int)((total - 80) * 0.125) / 2)),
        },
        Lr2Beta3Gauge.Hazard => new(BmsGaugeAlgorithm.Fixed, 1, 1, 0, 0, 0, 0, -1, -1, 0, []) { FailureThreshold = 0.02 },
        _ => throw new ArgumentOutOfRangeException(nameof(gauge)),
    };

    private static HealthConfiguration createHealth(BmsGaugeCalculator calculator)
    {
        var profile = calculator.Profile;
        return HealthRules.LatchedGauge(profile.MinHealth * 100, 100, profile.InitialHealth * 100, context =>
            context.Health.HasFailed ? -context.Health.Value : calculator.GetDeltaFor(context.Event.Result, context.Health.Value / 100) * 100,
            value => profile.IsFailed(value / 100), value => value >= profile.ClearThreshold * 100);
    }

    private static double noteDamage(int count) => count switch
    {
        < 20 => 10, < 30 => 10 - 2 * ((count - 20.0) / 10), < 45 => 7 - (count - 30.0) / 15,
        < 60 => 6 - (count - 45.0) / 15, < 125 => 5 - (count - 60.0) / 65,
        < 250 => 4 - (count - 125.0) / 125, < 500 => 3 - (count - 250.0) / 250,
        < 1000 => 2 - (count - 500.0) / 500, _ => 1,
    };
}

/// <summary>The judgement state for an LR2 beta3 tap or aggregate long note.</summary>
/// <param name="Timer">The pending head expiry or automatic tail settlement timer, or null after settlement.</param>
/// <param name="Head">The result recorded when a press starts a hold. Null for taps and holds without a judged press.</param>
/// <param name="HeadOffset">The signed press offset from the note start in microseconds using the client's whole-millisecond clock. Null before a press judgement or after passive expiry.</param>
/// <param name="Result">The final tap or aggregate hold result, or null while judgement is pending.</param>
/// <param name="TailOffset">The signed release offset from the chart tail in microseconds using the client's whole-millisecond clock. Null for taps, pending holds and passive settlement.</param>
/// <param name="Reason">The cause of tail settlement, or null for taps and pending holds.</param>
/// <param name="Ended">Whether the host ended an active hold. Defaults to false.</param>
internal sealed record Lr2Beta3NoteState(NoteTimer? Timer, ResultId? Head = null, long? HeadOffset = null,
                                       ResultId? Result = null, long? TailOffset = null, ReasonId? Reason = null, bool Ended = false) : NoteState
{
    /// <summary>The next scheduled update, or null after result settlement.</summary>
    public override NoteTimer? NextTimer => Timer;

    /// <summary>Whether the final tap or aggregate hold result has been assigned.</summary>
    public override bool Completed => Result != null;
}

/// <param name="timing">Head and optional tail timing bounds. A tail window selects the aggregate long-note rule.</param>
internal sealed class Lr2Beta3NoteRule(NoteTiming timing) : INoteTiming
{
    /// <summary>The head and optional tail timing bounds in microseconds for this rule.</summary>
    public NoteTiming Timing { get; } = timing;

    /// <summary>Whether the rule judges an aggregate long note.</summary>
    private bool hold => Timing.TailWindows != null;

    public ImmutableArray<NotePartState> GetParts(NoteContext context)
    {
        var state = (Lr2Beta3NoteState)context.State;
        return hold
            ? [new(NoteParts.HEAD, state.Head != null || state.Completed, Offset: state.HeadOffset, Result: state.Head ?? state.Result),
                new(NoteParts.BODY, state.Completed, state.Head != null && !state.Completed,
                    Reason: state.Ended ? HoldReasons.HOST_END : state.Reason == HoldReasons.DROP ? HoldReasons.DROP : null),
                new(NoteParts.TAIL, state.Completed, Offset: state.TailOffset, Result: state.Result, Reason: state.Reason)]
            : [new(NoteParts.TAP, state.Completed, Offset: state.HeadOffset, Result: state.Result)];
    }

    public NoteState CreateState(ChartNote note) => new Lr2Beta3NoteState(new NoteTimer(note.StartTime + Timing.HeadDeadline + 1, TimerOrder.BeforeInput));

    // Millisecond truncation can move a negative session timestamp forward.
    /// <summary>The inclusive earliest candidate offset in microseconds, accounting for truncation to whole milliseconds.</summary>
    long? INoteRule.EarliestCandidateOffset => Timing.EarliestInputOffset - 999;

    public InputCandidate? GetCandidate(NoteContext context, InputEvent input, int noteIndex)
    {
        var state = (Lr2Beta3NoteState)context.State;
        if (state.Head != null)
            return input.Pressed || !context.Input.Held ? new InputCandidate(noteIndex, context.Note.StartTime, 0, 0) : null;
        if (!input.Pressed)
            return null;

        var offset = Lr2Beta3Profile.QuantizeTime(input.Time) - context.Note.StartTime;
        if (Timing.HeadWindows.ResultFor(offset) is not { } grade)
            return null;

        // A late BAD can recurse into the next cell on the same press.
        return new InputCandidate(noteIndex, context.Note.StartTime, offset, grade == BmsResults.EMPTY_POOR ? 2 : 1,
            !hold && grade == BmsResults.BAD && offset > 0);
    }

    public NoteUpdate ApplyInput(NoteContext context, InputEvent input)
    {
        var state = (Lr2Beta3NoteState)context.State;
        if (state.Head != null && !input.Pressed)
            return release(context, state);

        var now = Lr2Beta3Profile.QuantizeTime(context.Time);
        var offset = now - context.Note.StartTime;
        var result = Timing.HeadWindows.ResultFor(offset) ?? BmsResults.EMPTY_POOR;
        if (result == BmsResults.EMPTY_POOR)
            return new NoteUpdate(state, [new NoteEmission(NoteParts.EMPTY, result, context.Note.StartTime, offset)]);

        if (!hold)
            return resolve(context, state, result, null, headOffset: offset);

        var completion = Math.Max(context.Note.EndTime, now) + Timing.TailDeadline;
        return NoteUpdate.Silent(state with { Head = result, HeadOffset = offset, Timer = new NoteTimer(completion, TimerOrder.BeforeInput) });
    }

    public NoteUpdate ApplyTimer(NoteContext context)
    {
        var state = (Lr2Beta3NoteState)context.State;
        return resolve(context, state, state.Head ?? BmsResults.POOR, state.Head != null ? HoldReasons.AUTOMATIC : hold ? HoldReasons.MISSED_HEAD : null);
    }

    public NoteUpdate ApplyEnd(NoteContext context)
    {
        var state = (Lr2Beta3NoteState)context.State;
        return !state.Completed && state.Head != null ? release(context, state, ended: true) : NoteUpdate.Silent(state);
    }

    private NoteUpdate release(NoteContext context, Lr2Beta3NoteState state, bool ended = false)
    {
        var offset = Lr2Beta3Profile.QuantizeTime(context.Time) - context.Note.EndTime;
        var dropped = offset < Timing.TailWindows!.EarliestOffset;
        return resolve(context, state, dropped ? BmsResults.BAD : state.Head!, dropped ? HoldReasons.DROP : HoldReasons.RELEASE,
            tailOffset: offset, ended: ended);
    }

    private NoteUpdate resolve(NoteContext context, Lr2Beta3NoteState state, ResultId result, ReasonId? reason,
                               long? headOffset = null, long? tailOffset = null, bool ended = false)
    {
        var offset = headOffset ?? state.HeadOffset;
        return new NoteUpdate(state with { Timer = null, HeadOffset = offset, TailOffset = tailOffset, Result = result, Reason = reason, Ended = ended },
            [new NoteEmission(hold ? NoteParts.TAIL : NoteParts.TAP, result, context.Note.StartTime, offset)]);
    }
}
