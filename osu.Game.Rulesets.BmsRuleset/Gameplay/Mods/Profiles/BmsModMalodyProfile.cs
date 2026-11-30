using System;
using System.Collections.Generic;
using System.Linq;
using RhythmEngine.Core;
using RhythmEngine.Profiles.Common;
using RhythmEngine.Profiles.Malody;
using osu.Framework.Bindables;
using osu.Framework.Extensions;
using osu.Framework.Localisation;
using osu.Game.Beatmaps;
using osu.Game.Configuration;
using osu.Game.Rulesets.BmsRuleset.Beatmaps;
using osu.Game.Rulesets.BmsRuleset.Beatmaps.Objects;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Configuration;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement.Profiles;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Mods.Gauge;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Mods.LongNoteMode;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Replays;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Scoring;
using osu.Game.Rulesets.BmsRuleset.Localisation;
using osu.Game.Rulesets.BmsRuleset.UI.Gameplay.Drawables.Objects.Presentation;
using osu.Game.Rulesets.BmsRuleset.UI.SongSelect.Lamp;
using osu.Game.Rulesets.Difficulty;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;

namespace osu.Game.Rulesets.BmsRuleset.Gameplay.Mods.Profiles;

public enum BmsMalodyClient
{
    [LocalisableDescription(typeof(BmsStrings), nameof(BmsStrings.MalodyClassicPc))]
    ClassicPc = MalodyClient.ClassicPc,

    [LocalisableDescription(typeof(BmsStrings), nameof(BmsStrings.MalodyClassicMobile))]
    ClassicMobile = MalodyClient.ClassicMobile,

    [LocalisableDescription(typeof(BmsStrings), nameof(BmsStrings.MalodyVStandard))]
    VStandard = MalodyClient.VStandard,

    [LocalisableDescription(typeof(BmsStrings), nameof(BmsStrings.MalodyVPro))]
    VPro = MalodyClient.VPro,
}

public enum BmsMalodyJudge
{
    [LocalisableDescription(typeof(BmsStrings), nameof(BmsStrings.MalodyAmateur))]
    Amateur = MalodyJudge.Amateur,

    [LocalisableDescription(typeof(BmsStrings), nameof(BmsStrings.MalodyBeginner))]
    Beginner = MalodyJudge.Beginner,

    [LocalisableDescription(typeof(BmsStrings), nameof(BmsStrings.MalodyClimber))]
    Climber = MalodyJudge.Climber,

    [LocalisableDescription(typeof(BmsStrings), nameof(BmsStrings.MalodyDancer))]
    Dancer = MalodyJudge.Dancer,

    [LocalisableDescription(typeof(BmsStrings), nameof(BmsStrings.MalodyExpert))]
    Expert = MalodyJudge.Expert,
}

public sealed class BmsModMalodyProfile : Mod, IApplicableToGameplayProfile, IApplicableAfterBeatmapConversion, IApplicableToDifficulty,
                                            IApplicableToScoreSelection, IScoreSelectionRule, IRequiresStandardLongNotes
{
    public override string Name => BmsStrings.ModMalodyProfileName.ToString();

    public override string Acronym => BmsStrings.ModMalodyProfileAcronym.ToString();

    public override LocalisableString Description => BmsStrings.ModMalodyProfile;

    public override ModType Type => ModType.Fun;

    [SettingSource(typeof(BmsStrings), nameof(BmsStrings.MalodyClient), nameof(BmsStrings.MalodyClientDescription))]
    public Bindable<BmsMalodyClient> Client { get; } = new(BmsMalodyClient.ClassicPc);

    [SettingSource(typeof(BmsStrings), nameof(BmsStrings.MalodyJudge), nameof(BmsStrings.MalodyJudgeDescription))]
    public Bindable<BmsMalodyJudge> Judge { get; } = new(BmsMalodyJudge.Climber);

    public override Type[] IncompatibleMods =>
    [
        typeof(IApplicableToGameplayProfile), typeof(BmsModChargeNote), typeof(BmsModHellChargeNote),
        typeof(BmsModGauge), typeof(BmsModAutoGauge),
    ];

    protected override LocalisableString GetSettingTooltipText(IBindable bindable) => bindable switch
    {
        Bindable<BmsMalodyClient> client => client.Value.GetLocalisableDescription(),
        Bindable<BmsMalodyJudge> judge => judge.Value.GetLocalisableDescription(),
        _ => base.GetSettingTooltipText(bindable),
    };

    public IScoreSelectionRule ScoreSelectionRule => this;

    bool IScoreSelectionRule.IsScoreEligible(IReadOnlyList<Mod> scoreMods, IReadOnlyList<Mod> selectedMods)
        => EqualityComparer<Mod>.Default.Equals(scoreMods.OfType<BmsModMalodyProfile>().FirstOrDefault(),
            selectedMods.OfType<BmsModMalodyProfile>().FirstOrDefault());

    GameplayProfile IApplicableToGameplayProfile.ApplyToGameplayProfile(GameplayProfile profile, IEnumerable<Mod> mods)
        => new MalodyGameplayProfile(new MalodyOptions((MalodyClient)Client.Value, (MalodyJudge)Judge.Value));

    public void ApplyToBeatmap(IBeatmap beatmap)
    {
        var bms = (BmsBeatmap)beatmap;
        bms.HitObjects.RemoveAll(note => note is BmsLandmine);
        bms.LockedLongNoteMode = BmsLongNoteMode.LongNote;
        foreach (var hold in bms.HitObjects.OfType<BmsLongNote>())
            hold.Kind = KeyNoteKind.Hold;
    }

    public void ApplyToDifficulty(BeatmapDifficulty difficulty) => difficulty.DrainRate = (float)BmsLongNoteMode.LongNote;

    private sealed class MalodyGameplayProfile(MalodyOptions options) : GameplayProfile
    {
        // Malody score is normalized for osu! storage; the displayed rank also uses osu!'s accuracy bands.
        private static readonly AccuracyGrades grades = new(.95, .9, .8, .7);

        private TimingWindows headWindows => options.Client switch
        {
            MalodyClient.ClassicPc => MalodyProfile.PcWindows(options.Judge),
            MalodyClient.ClassicMobile => MalodyProfile.ClassicMobileWindows(options.Judge),
            _ => MalodyProfile.VWindows(options.Judge, options.Client == MalodyClient.VPro),
        };

        // BMS can carry holds shorter than one engine tick, while Malody requires distinct endpoints.
        internal override (long Start, long End) EngineNoteTimes(KeyNoteKind kind, long start, long end)
            => (start, kind == KeyNoteKind.Hold ? Math.Max(start + 1, end) : end);

        internal override (Chart Chart, SessionConfiguration Configuration) Compile(BmsHitObject[] objects, KeyChart source, BmsBeatmap beatmap,
                                                                                    Func<IEnumerable<KeySoundMarker>> collectKeySoundMarkers)
        {
            var compiled = MalodyProfile.Create(source, options);
            var endTime = source.EndTime;
            return (compiled.Chart, compiled.Configuration with
            {
                IsComplete = context => context.NotesRetired && context.Time >= endTime,
                KeySounds = KeySoundPolicy.FirstOf(KeySoundPolicies.JudgedPress(), KeySoundPolicies.HoldPress(),
                    KeySoundPolicies.PassedOrFirst(compiled.Chart, collectKeySoundMarkers())),
            });
        }

        internal override IEnumerable<RulesetBeatmapAttribute> BeatmapAttributes(IBeatmapInfo beatmapInfo, IReadOnlyCollection<Mod> mods, BeatmapDifficulty adjustedDifficulty)
        {
            var judge = (BmsMalodyJudge)options.Judge;
            yield return new RulesetBeatmapAttribute(BmsStrings.MalodyJudge, BmsStrings.MalodyJudgeAcronym.ToString(), (float)judge, (float)judge, (float)MalodyJudge.Expert)
            {
                Description = judge.GetLocalisableDescription(),
                AdditionalMetrics = [.. headWindows.Entries.Where(window => window.Result != MalodyResults.MISS)
                    .Select(window => new RulesetBeatmapAttribute.AdditionalMetric(JudgementLabel(HitResultFor(window.Result)),
                        BmsStrings.TimingWindow(Time.ToMilliseconds(window.Early), Time.ToMilliseconds(window.Late)), JudgementColour(HitResultFor(window.Result))))],
            };
        }

        internal override double RatingWindowFor(BmsBeatmap beatmap)
            => Time.ToMilliseconds(headWindows.Entries.Single(window => window.Result == MalodyResults.COOL).Late);

        internal override BmsLongNotePresentation LongNotePresentation(BmsLongNote note, NoteSnapshot snapshot, in BmsLongNotePresentationContext context)
        {
            var head = snapshot.Parts.Single(part => part.Part == NoteParts.HEAD);
            var active = snapshot.Parts.Single(part => part.Part == NoteParts.BODY).Active && context.Held;
            var keepBody = context.Time < note.EndTime;
            return new BmsLongNotePresentation(head.Resolved, true, keepBody, !keepBody, true, note.EndTime)
            {
                PrepareHeadPin = active,
                HeadReached = context.Time >= note.StartTime,
                KeepVisibleAfterHit = keepBody,
            }.WithHoldFeedback(active ? HoldFeedback.All : HoldFeedback.None, head.Resolved);
        }

        internal override IEnumerable<BmsAutoGenerator.ActionPoint> GenerateAutoplayActions(BmsBeatmap beatmap, BmsEngineChart compiled)
        {
            foreach (var lane in compiled.Chart.Notes.GroupBy(note => note.Lane))
            {
                if (BmsKeyBindingConfiguration.ActionForColumn(beatmap.LayoutVariant, lane.Key) is not { } action)
                    continue;

                var notes = lane.ToArray();
                for (var i = 0; i < notes.Length; i++)
                {
                    var note = notes[i];
                    var start = Time.ToMilliseconds(note.StartTime);
                    var next = i + 1 < notes.Length ? Time.ToMilliseconds(notes[i + 1].StartTime) : (double?)null;
                    // Let the final body tick settle before lifting, unless the next head needs the same key.
                    var release = compiled.Objects[note.Id] is BmsLongNote
                        ? Math.Min(Time.ToMilliseconds(note.EndTime + 1), next ?? double.PositiveInfinity)
                        : TapReleaseTime(start, next);
                    yield return new BmsAutoGenerator.ActionPoint(start, action, true);
                    yield return new BmsAutoGenerator.ActionPoint(release, action, false);
                }
            }
        }

        internal override HitResult HitResultFor(ResultId? result) => result switch
        {
            null => HitResult.None,
            var id when id == MalodyResults.BEST => HitResult.Perfect,
            var id when id == MalodyResults.COOL => HitResult.Great,
            var id when id == MalodyResults.GOOD => HitResult.Good,
            var id when id == MalodyResults.MISS => HitResult.Miss,
            var id when id == MalodyResults.HOLD_TICK => HitResult.LargeTickHit,
            var id when id == MalodyResults.HOLD_DROP => HitResult.ComboBreak,
            var id when id == MalodyResults.CRITICAL => HitResult.None,
            _ => throw new ArgumentOutOfRangeException(nameof(result), result, null),
        };

        internal override GameplayEventKind EventKind(JudgementEvent result)
            => result.Result == MalodyResults.CRITICAL ? GameplayEventKind.Auxiliary : base.EventKind(result);

        internal override IEnumerable<KeyValuePair<HitResult, int>> MaximumAuxiliaryResults(ChartNote note)
            => MalodyProfile.GetHoldTicks(note) is > 0 and var ticks ? [new(HitResult.LargeTickHit, ticks)] : [];

        internal override int AccuracyValue(HitResult result) => result switch
        {
            HitResult.Perfect => (int)MalodyProfile.GetResultValue(MalodyResults.BEST).Accuracy,
            HitResult.Great => (int)MalodyProfile.GetResultValue(MalodyResults.COOL).Accuracy,
            HitResult.Good => (int)MalodyProfile.GetResultValue(MalodyResults.GOOD).Accuracy,
            _ => 0,
        };

        internal override ScoreRank RankFromScore(double accuracy, IReadOnlyDictionary<HitResult, int> results) => ToRank(grades.GradeFor(accuracy));

        internal override double AccuracyCutoffFromRank(ScoreRank rank) => grades.CutoffFor(ToGrade(rank));

        internal override LocalisableString ScoreLabel => BmsStrings.ResultScore;

        internal override double DisplayScore(double score, double engineMaximum) => BmsScoreProcessor.StandardisedScore(score, engineMaximum);

        internal override double? StoredScore(ScoreInfo score, double? knownMaximum = null) => score.TotalScoreWithoutMods;

        internal override double? StoredMaximumScore(ScoreInfo score) => null;

        internal override LocalisableString RankLabel(ScoreRank rank) => BmsStrings.RankLetter(rank switch
        {
            ScoreRank.X or ScoreRank.XH => "ss",
            ScoreRank.S or ScoreRank.SH => "s",
            ScoreRank.A => "a",
            ScoreRank.B => "b",
            ScoreRank.C => "c",
            ScoreRank.D => "d",
            _ => "f",
        });

        internal override HitResult CustomJudgementImageSlot(HitResult result) => result == HitResult.Miss ? HitResult.Meh : result;

        internal override LocalisableString JudgementLabel(HitResult result) => result switch
        {
            HitResult.Perfect => BmsStrings.MalodyBest,
            HitResult.Great => BmsStrings.MalodyCool,
            HitResult.Good => BmsStrings.MalodyGood,
            HitResult.Miss => BmsStrings.MalodyMiss,
            _ => BmsStrings.MalodyUnscored,
        };

        internal override BmsLamp LampFor(ScoreInfo score)
        {
            if (score.Rank == ScoreRank.F)
                return BmsLamp.Failed;
            if (score.Statistics.GetValueOrDefault(HitResult.Miss) > 0 || score.Statistics.GetValueOrDefault(HitResult.ComboBreak) > 0 || score.MaxCombo == 0)
                return BmsLamp.Clear;
            if (score.Statistics.GetValueOrDefault(HitResult.Good) > 0)
                return BmsLamp.FullCombo;
            return score.Statistics.GetValueOrDefault(HitResult.Great) > 0 ? BmsLamp.Perfect : BmsLamp.Max;
        }
    }
}
