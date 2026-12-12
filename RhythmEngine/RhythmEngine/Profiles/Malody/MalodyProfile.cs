using System.Collections.Immutable;
using RhythmEngine.Core;
using RhythmEngine.Profiles.Common;
using RhythmEngine.Profiles.Patterns;

namespace RhythmEngine.Profiles.Malody;

/// <summary>Selects a Malody client rule family. Classic is pinned to 4.3.7; V clients also use <see cref="MalodyVVersion"/>.</summary>
public enum MalodyClient
{
    /// <summary>Classic PC 4.3.7: PC timing windows, a 160 ms head expiry offset and 110 ms of early hold-release lenience.</summary>
    ClassicPc,

    /// <summary>Classic mobile, based on Android 4.3.7: wider mobile windows, a 170 ms head expiry offset and 130 ms of early release lenience.</summary>
    ClassicMobile,

    /// <summary>V Standard uses the wider base windows; VVersion determines the exact boundaries and hold settlement rules.</summary>
    VStandard,

    /// <summary>V Pro uses narrower base windows and shares the selected VVersion's rule implementation with VStandard.</summary>
    VPro,
}

/// <summary>Malody judge difficulty, ordered from lenient to strict, affecting base windows, score multipliers and default health penalties.</summary>
/// <remarks>
/// Listed window adjustments apply to the client's BEST/COOL/GOOD bases; MISS boundaries follow the client-specific rules.
/// V window scaling, conversion and custom calibration are applied through their own settings.
/// </remarks>
public enum MalodyJudge
{
    /// <summary>The most lenient judge: adds 20 ms to base windows, uses a 78% score multiplier and 1x default GOOD/MISS damage.</summary>
    Amateur,

    /// <summary>Adds 10 ms to base windows, uses an 85% score multiplier and 2x default GOOD/MISS damage.</summary>
    Beginner,

    /// <summary>The default judge: unadjusted base windows, a 100% score multiplier and 3x default GOOD/MISS damage.</summary>
    Climber,

    /// <summary>Narrows base windows by 8 ms, uses a 110% score multiplier and 4x default GOOD/MISS damage.</summary>
    Dancer,

    /// <summary>The strictest judge: narrows base windows by 16 ms, uses a 120% score multiplier and 5x default GOOD/MISS damage.</summary>
    Expert,
}

/// <summary>Pins Malody V rules so window boundaries and hold behaviour from different releases are not mixed. Only affects V clients.</summary>
public enum MalodyVVersion
{
    /// <summary>The RC 2.0 model, limited to its verified release and timing options; JudgeAtEnd, window scaling and conversion are unsupported.</summary>
    Rc20,

    /// <summary>The default 6.7.22 rules, with separate tail judgements and native float window boundaries; supports JudgeAtEnd, scaling and conversion.</summary>
    V6722,
}

/// <summary>
/// Optional overrides for host-defined gauges or timing calibration.
/// </summary>
/// <param name="Health">Replacement health configuration. Null selects the built-in Malody health rules.</param>
/// <param name="MobileWindows">Replacement head timing windows in microseconds, keyed by judge for Classic Mobile and V Standard. Null or a missing judge entry selects the built-in windows.</param>
public sealed record MalodyCalibration(HealthConfiguration? Health = null, ImmutableDictionary<MalodyJudge, TimingWindows>? MobileWindows = null);

/// <summary>Client, judge and timing options for the Malody Key profile.</summary>
/// <param name="Client">Client rule family. Defaults to <see cref="MalodyClient.ClassicPc"/>.</param>
/// <param name="Judge">Judge difficulty used for windows, score and built-in health changes. Defaults to <see cref="MalodyJudge.Climber"/>.</param>
/// <param name="JudgeAtEnd">Whether V 6.7.22 scores a separate hold-tail judgement. Defaults to false.</param>
/// <param name="FailOnEmpty">Whether the built-in health rules latch a failure when health reaches zero. Defaults to true.</param>
/// <param name="AllowEarlyMiss">Whether the V profiles allow a press in the early Miss window to score a Miss. Defaults to true.</param>
/// <param name="VVersion">Rules version for V Standard and V Pro. Defaults to <see cref="MalodyVVersion.V6722"/>.</param>
/// <param name="WindowScale">Positive multiplier for V 6.7.22 judgement window widths. Defaults to 1.</param>
/// <param name="WindowConversionPercent">V 6.7.22 timing conversion percentage from 0 through 100. Positive values widen the Best and Cool bounds toward Good and can adjust the nominal Miss bound. Defaults to zero.</param>
public sealed record MalodyOptions(
    MalodyClient Client = MalodyClient.ClassicPc,
    MalodyJudge Judge = MalodyJudge.Climber,
    bool JudgeAtEnd = false,
    bool FailOnEmpty = true,
    bool AllowEarlyMiss = true,
    MalodyVVersion VVersion = MalodyVVersion.V6722,
    float WindowScale = 1,
    int WindowConversionPercent = 0);

public static class MalodyProfile
{
    /// <summary>Time in microseconds between consecutive hold-body ticks.</summary>
    internal const long HOLD_TICK_INTERVAL = 100_000;

    /// <summary>Base score points, accuracy points and combo changes for Malody judgement grades.</summary>
    private static readonly ImmutableDictionary<ResultId, ResultValue> result_values = ProfileSupport.Values(
        (MalodyResults.BEST, 1000, 1000, ComboChange.Increment), (MalodyResults.COOL, 750, 750, ComboChange.Increment),
        (MalodyResults.GOOD, 400, 400, ComboChange.Increment), (MalodyResults.MISS, 0, 0, ComboChange.Reset));

    /// <summary>Malody gameplay variant with standardised grade bands; not a native client rank scale.</summary>
    public static ResultRules GameplayResults { get; } = new(result_values, new AccuracyGrades(.95, .9, .8, .7), static play =>
    {
        if (play.PeakCombo == 0 || play.Has(MalodyResults.MISS) || play.Has(MalodyResults.HOLD_DROP))
            return ClearAchievement.Clear;
        if (play.Has(MalodyResults.GOOD)) return ClearAchievement.FullCombo;

        return play.Has(MalodyResults.COOL) ? ClearAchievement.Perfect : ClearAchievement.Max;
    });

    public static TimingWindows PcWindows(MalodyJudge judge)
        => classicWindows(judge, false);

    public static TimingWindows ClassicMobileWindows(MalodyJudge judge)
        => classicWindows(judge, true);

    public static TimingWindows VWindows(MalodyJudge judge, bool pro, bool allowEarlyMiss = true,
                                         MalodyVVersion version = MalodyVVersion.V6722, float scale = 1, int conversionPercent = 0)
    {
        if (version == MalodyVVersion.V6722)
            return MalodyVTiming.Create(judge, pro, allowEarlyMiss, scale, conversionPercent).Windows;

        if (version != MalodyVVersion.Rc20 || scale != 1 || conversionPercent != 0)
            throw new ArgumentOutOfRangeException(nameof(version));

        var entries = classicWindows(judge, !pro).Entries;
        return new TimingWindows(entries.Select((window, i) => i < 3
            ? window with { IncludeEarly = false, IncludeLate = false }
            : window with { Early = allowEarlyMiss ? window.Early : 0, Late = -window.Early }));
    }

    private static TimingWindows classicWindows(MalodyJudge judge, bool mobile)
    {
        if (!Enum.IsDefined(judge))
            throw new ArgumentOutOfRangeException(nameof(judge));

        var offset = new[] { 20, 10, 0, -8, -16 }[(int)judge];
        var entries = ProfileSupport.Symmetric((MalodyResults.BEST, (mobile ? 45 : 36) + offset), (MalodyResults.COOL, (mobile ? 85 : 76) + offset),
            (MalodyResults.GOOD, (mobile ? 130 : 110) + offset)).Entries;
        return new TimingWindows([
            .. entries, new TimingWindow(MalodyResults.MISS, -Time.FromMilliseconds((mobile ? 170 : 160) + offset),
                Time.FromMilliseconds(mobile ? 170 : 160)),
        ]);
    }

    private static readonly ImmutableDictionary<(MalodyClient, MalodyJudge, MalodyVVersion), ProfileDescriptor> descriptors =
        (from client in Enum.GetValues<MalodyClient>()
         from judge in Enum.GetValues<MalodyJudge>()
         from version in Enum.GetValues<MalodyVVersion>()
         let classic = client is MalodyClient.ClassicPc or MalodyClient.ClassicMobile
         where !classic || version == MalodyVVersion.V6722
         select ((client, judge, version), Descriptor: createDescriptor(client, judge, version, classic)))
        .ToImmutableDictionary(entry => entry.Item1, entry => entry.Descriptor);

    private static ProfileDescriptor createDescriptor(MalodyClient client, MalodyJudge judge, MalodyVVersion version, bool classic)
    {
        return new ProfileDescriptor($"malody-key-{client}-{judge}-{(classic ? "4.3.7" : version)}",
            classic ? "malody-4.3.7-pc-d0cf9ecb493f-android-7b6f5650481f" : version == MalodyVVersion.V6722 ? "malody-v-6.7.22-2f1a4f10a95c" : "malody-v-rc2.0-21c73a27b7e1",
            EvidenceLevel.StaticBinary,
            [
                "https://mzh.moegirl.org.cn/Malody", "https://cbo17ty22x.feishu.cn/wiki/wikcnNkrL0temn9FWmRTUYryv2e",
                "https://cbo17ty22x.feishu.cn/wiki/wikcnrF2fKHoDnC6q8tJKPvx2Ph",
                "https://malody.en.uptodown.com/android/download",
            ],
            [
                "Comparisons pin classic 4.3.7 PC/Android, V RC 2.0 or V 6.7.22 explicitly. Binary-equivalent input uses the clients' integer millisecond song clock.",
                !classic && version == MalodyVVersion.Rc20
                    ? "RC 2.0 has static binary comparisons; the independently executed native fixtures cover classic 4.3.7 and V 6.7.22, not this RC."
                    : "Native fixtures cover timing, release/tick state, score arithmetic and Key routing/expiry blocks; V 6.7.22 also covers repeat dispatch. Application scheduling and physical control-count bookkeeping remain outside those fixtures.",
                "V's F toggle is read by Slide's load path and replay recording; P is read by the pause panel. Neither adds a Key judgement policy. Pause and physical control mapping remain host responsibilities.",
            ]);
    }

    public static CompiledProfile CompileGameplay(KeyChart source, MalodyOptions options, IEnumerable<KeySoundMarker> markers)
    {
        var preset = Create(source, options);
        return preset with
        {
            Results = GameplayResults,
            Descriptor = preset.Descriptor with
            {
                Evidence = EvidenceLevel.GameplayVariant,
                Limitations = ["Malody key rules with chart-end gating and BMS keysound sources."],
            },
            Configuration = preset.Configuration with
            {
                IsComplete = ProfileSupport.CompleteAfter(source.EndTime),
                KeySounds = KeySoundPolicy.FirstOf(KeySoundPolicies.JudgedPress(), KeySoundPolicies.HoldPress(),
                    KeySoundPolicies.PassedOrFirst(preset.Chart, markers)),
            },
        };
    }

    public static CompiledProfile Create(KeyChart source, MalodyOptions? options = null) => Create(source, new MalodyCalibration(), options);

    public static CompiledProfile Create(KeyChart source, MalodyCalibration calibration, MalodyOptions? options = null)
    {
        options ??= new MalodyOptions();
        var (windows, timing, classic) = resolveTiming(options, calibration);
        var chart = compileChart(source, windows, options, timing);
        var descriptor = descriptors[(options.Client, options.Judge, classic ? MalodyVVersion.V6722 : options.VVersion)];
        var health = calibration.Health ?? createHealth(options);
        var configuration = new SessionConfiguration(descriptor.Id, createScore(options.Judge, !classic), health, ProfileSupport.Oldest)
        {
            Autoplay = static (compiled, _) => Autoplay.PlanByLane(compiled, Autoplay.JudgementTimes,
                static note => note.EndTime > note.StartTime,
                // Give the final body tick one engine tick before lifting, unless the next head needs the key.
                static (note, _, next) => Math.Min(Time.ToMilliseconds(note.EndTime + 1), next ?? double.PositiveInfinity)),
        };
        return new CompiledProfile(chart, configuration, descriptor)
        {
            EventKind = static result => result.Result == MalodyResults.CRITICAL ? GameplayEventKind.Auxiliary : CompiledProfile.DefaultEventKind(result),
            HoldPresentation = timing == null ? presentClassicHold : presentCurrentVHold,
        };
    }

    /// <summary>Uses the same default client and version windows as compilation without building a chart.</summary>
    public static TimingWindows HeadWindows(MalodyOptions options) => resolveTiming(options, null).Windows;

    private static (TimingWindows Windows, MalodyVTiming? Timing, bool Classic) resolveTiming(MalodyOptions options, MalodyCalibration? calibration)
    {
        if (!Enum.IsDefined(options.Client) || !Enum.IsDefined(options.Judge) || !Enum.IsDefined(options.VVersion))
            throw new ArgumentOutOfRangeException(nameof(options));

        var classic = options.Client is MalodyClient.ClassicPc or MalodyClient.ClassicMobile;
        if (classic && (options.JudgeAtEnd || !options.AllowEarlyMiss || options.WindowScale != 1 || options.WindowConversionPercent != 0))
            throw new ArgumentException("These judgement options belong to Malody V.", nameof(options));
        if (!classic && options.VVersion == MalodyVVersion.Rc20 && (options.JudgeAtEnd || options.WindowScale != 1 || options.WindowConversionPercent != 0))
            throw new ArgumentException("The RC 2.0 profile only defines its verified release policy and timing options.", nameof(options));

        var timing = !classic && options.VVersion == MalodyVVersion.V6722
            ? MalodyVTiming.Create(options.Judge, options.Client == MalodyClient.VPro, options.AllowEarlyMiss, options.WindowScale, options.WindowConversionPercent)
            : null;

        var windows = options.Client switch
        {
            MalodyClient.ClassicMobile => calibration?.MobileWindows?.GetValueOrDefault(options.Judge) ?? ClassicMobileWindows(options.Judge),
            MalodyClient.VStandard => calibration?.MobileWindows?.GetValueOrDefault(options.Judge) ?? timing?.Windows ?? VWindows(options.Judge, false, options.AllowEarlyMiss, options.VVersion),
            MalodyClient.VPro => timing?.Windows ?? VWindows(options.Judge, true, options.AllowEarlyMiss, options.VVersion),
            _ => PcWindows(options.Judge),
        };
        if (timing != null)
            timing = timing with { Windows = windows };
        return (windows, timing, classic);
    }

    private static HoldPresentation presentClassicHold(KeyNoteKind kind, NoteSnapshot snapshot, in HoldPresentationContext context)
        => presentHold(snapshot, context, stopOnJudge: false);

    private static HoldPresentation presentCurrentVHold(KeyNoteKind kind, NoteSnapshot snapshot, in HoldPresentationContext context)
        => presentHold(snapshot, context, stopOnJudge: true);

    private static HoldPresentation presentHold(NoteSnapshot snapshot, in HoldPresentationContext context, bool stopOnJudge)
    {
        var head = snapshot.Parts.Single(part => part.Part == NoteParts.HEAD);
        var active = snapshot.Parts.Single(part => part.Part == NoteParts.BODY).Active && context.Held;
        // V 6.7.22 defaults to StopOnJudge and removes completed notes from the display.
        var keepBody = context.Time < context.EndTime && (!stopOnJudge || !snapshot.Completed);
        var headReached = context.Time >= context.StartTime;
        var feedback = active ? HoldFeedback.All : HoldFeedback.None;
        if (stopOnJudge && headReached && keepBody)
            feedback |= HoldFeedback.PinHead;

        return new HoldPresentation(head.Resolved, keepBody, !keepBody, true, context.EndTime)
        {
            PrepareHeadPin = active,
            HeadReached = headReached,
            KeepVisibleAfterHit = keepBody,
        }.WithHoldFeedback(feedback, head.Resolved);
    }

    private static Chart compileChart(KeyChart source, TimingWindows windows, MalodyOptions options, MalodyVTiming? timing)
    {
        var rules = new Dictionary<KeyNoteKind, INoteRule>();
        var ticks = source.Notes.Where(n => n.Kind == KeyNoteKind.Hold && n.EndTime - n.StartTime >= HOLD_TICK_INTERVAL)
            .Select(n => new ComboTicks(n.Id, MalodyResults.HOLD_TICK, (int)((n.EndTime - n.StartTime) / HOLD_TICK_INTERVAL)));
        return source.Compile(note =>
        {
            if (note.Kind == KeyNoteKind.Hold && note.EndTime <= note.StartTime)
                throw new ArgumentException("Malody holds require a positive duration.", nameof(source));

            if (!rules.TryGetValue(note.Kind, out var rule))
                rules.Add(note.Kind, rule = createRule(note.Kind, windows, options, timing));
            return rule;
        }, note => scoringOpportunities(note, options, timing), ticks);
    }

    private static INoteRule createRule(KeyNoteKind kind, TimingWindows windows, MalodyOptions options, MalodyVTiming? timing)
    {
        if (kind is not (KeyNoteKind.Tap or KeyNoteKind.Hold))
            throw ProfileSupport.Unsupported("Malody Key", kind);

        if (timing != null)
            return new MalodyVCurrentRule(timing, kind == KeyNoteKind.Hold, options.JudgeAtEnd);

        var deadline = options.Client switch
        {
            MalodyClient.ClassicPc => Time.FromMilliseconds(160),
            MalodyClient.ClassicMobile => Time.FromMilliseconds(170),
            _ => windows.Entries[^1].Late,
        };
        if (kind == KeyNoteKind.Tap)
            return new TapRule(new TapConfiguration(windows, deadline, MalodyResults.MISS));

        if (options.Client is MalodyClient.ClassicPc or MalodyClient.ClassicMobile)
            return new MalodyClassicHoldRule(windows, deadline, Time.FromMilliseconds(options.Client == MalodyClient.ClassicMobile ? 130 : 110));

        return new MalodyVHoldRule(windows);
    }

    private static ImmutableArray<ScoringOpportunity> scoringOpportunities(KeyNote note, MalodyOptions options, MalodyVTiming? timing)
        => note.Kind switch
        {
            KeyNoteKind.Tap => [new ScoringOpportunity(note.Id, timing != null ? NoteParts.HEAD : NoteParts.TAP, 1000)],
            KeyNoteKind.Hold when timing != null && options.JudgeAtEnd =>
                [new ScoringOpportunity(note.Id, NoteParts.HEAD, 1000), new ScoringOpportunity(note.Id, NoteParts.TAIL, 1000)],
            KeyNoteKind.Hold => [new ScoringOpportunity(note.Id, NoteParts.HEAD, 1000)],
            _ => [],
        };

    private static ScoreConfiguration createScore(MalodyJudge judge, bool vScore)
    {
        var multiplier = judge switch
        {
            MalodyJudge.Amateur => 78, MalodyJudge.Beginner => 85, MalodyJudge.Climber => 100,
            MalodyJudge.Dancer => 110, _ => 120,
        };
        return new ScoreConfiguration(new ScoreState { Bonus = 1 }, (state, context) =>
        {
            if (context.Event.Result == MalodyResults.CRITICAL)
                return state with { Counters = state.Counters.SetItem(MalodyCounters.CRITICAL, state.Counters.GetValueOrDefault(MalodyCounters.CRITICAL) + 1) };
            if (context.Event.Result == MalodyResults.HOLD_TICK)
                return state with
                {
                    Combo = state.Combo + 1,
                    MaximumCombo = Math.Max(state.MaximumCombo, state.Combo + 1),
                    ResultCounts = state.ResultCounts.SetItem(MalodyResults.HOLD_TICK, state.ResultCounts.GetValueOrDefault(MalodyResults.HOLD_TICK) + 1),
                };
            if (context.Event.Result == MalodyResults.HOLD_DROP)
                return state with
                {
                    Bonus = Math.Max(0, (int)Math.Round(state.Bonus * 100) - 32) / 100.0,
                    Combo = 0,
                    ResultCounts = state.ResultCounts.SetItem(MalodyResults.HOLD_DROP, state.ResultCounts.GetValueOrDefault(MalodyResults.HOLD_DROP) + 1),
                };
            if (context.Opportunity == null)
                return state;

            var change = context.Event.Result switch
            {
                var id when id == MalodyResults.BEST => 1,
                var id when id == MalodyResults.COOL => -2,
                var id when id == MalodyResults.GOOD => -8,
                _ => -32,
            };
            // The native client's bonus is an integer percentage, independent of its float HP field.
            var bonus = Math.Clamp((int)Math.Round(state.Bonus * 100) + change, 0, 100) / 100.0;
            var next = ProfileSupport.Accumulate(state, context, result_values);

            if (vScore)
            {
                // V multiplies by a single-precision bonus factor before accumulating a double score.
                var raw = state.Counters.GetValueOrDefault(MalodyCounters.MALODY_RAW_SCORE)
                          + result_values[context.Event.Result].Score * (multiplier / 100.0) * ((float)(bonus * 100) / 100 + 1);
                return next with { Score = Math.Floor(raw), Bonus = bonus, Counters = state.Counters.SetItem(MalodyCounters.MALODY_RAW_SCORE, raw) };
            }

            // All built-in multipliers have two decimal places; fixed units preserve fractional credit across hits.
            var units = state.Counters.GetValueOrDefault(MalodyCounters.MALODY_SCORE_UNITS)
                        + result_values[context.Event.Result].Score * (100 + (int)Math.Round(bonus * 100)) * multiplier;
            return next with
            {
                Score = Math.Floor(units / 10000),
                Bonus = bonus,
                Counters = state.Counters.SetItem(MalodyCounters.MALODY_SCORE_UNITS, units),
            };
        }, plan => plan.Opportunities.Length * 2000.0 * multiplier / 100);
    }

    private static HealthConfiguration createHealth(MalodyOptions options)
    {
        var judgeScale = (int)options.Judge + 1;
        return HealthRules.LatchedGauge(0, 1, 1, context =>
        {
            var delta = context.Event.Result switch
            {
                var id when id == MalodyResults.BEST => 0.012f,
                var id when id == MalodyResults.COOL => 0.004f,
                var id when id == MalodyResults.GOOD => -0.02f * judgeScale,
                var id when id == MalodyResults.MISS => -0.05f * judgeScale,
                var id when id == MalodyResults.HOLD_DROP || id == MalodyResults.HOLD_TICK || id == MalodyResults.CRITICAL => 0,
                _ => throw new InvalidOperationException($"Undefined Malody health result {context.Event.Result}."),
            };
            return (float)context.Health.Value + delta - context.Health.Value;
        }, value => options.FailOnEmpty && value <= 0, value => !options.FailOnEmpty || value > 0);
    }
}
