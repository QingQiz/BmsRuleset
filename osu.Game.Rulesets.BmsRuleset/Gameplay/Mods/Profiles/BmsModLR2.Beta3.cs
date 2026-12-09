using System;
using System.Collections.Generic;
using System.Linq;
using RhythmEngine.Core;
using RhythmEngine.Profiles.Bms;
using RhythmEngine.Profiles.Common;
using osu.Game.Rulesets.BmsRuleset.Beatmaps;
using osu.Game.Rulesets.BmsRuleset.Beatmaps.Objects;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Configuration;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement.Framework;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Scoring.Gauge;
using osu.Game.Rulesets.BmsRuleset.Localisation;
using osu.Game.Rulesets.BmsRuleset.UI;
using osu.Game.Rulesets.Difficulty;
using osu.Game.Rulesets.Scoring;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement.Profiles;

namespace osu.Game.Rulesets.BmsRuleset.Gameplay.Mods.Profiles;

public partial class BmsModLr2
{
    private sealed class Lr2Beta3GameplayProfile : BmsGameplayProfile
    {
        internal static readonly Lr2Beta3GameplayProfile ORIGINAL = new();

        private Lr2Beta3GameplayProfile()
        {
        }

        // The original preset does not support the window-removal mods.
        internal override BmsGameplayProfile WithJudgementModifier(BmsJudgementModifiers modifier) => this;

        internal override bool SupportsGauge(BmsGaugeType type) => originalGauge(type) != null;

        internal override BmsGaugeProfile CreateGaugeProfile(BmsGaugeType type, BmsGaugeProfileFamily family)
            => Lr2Beta3Profile.CreateGaugeProfile(originalGauge(type)!.Value);

        protected override double? NormalizeGaugeTotal(double? total) => originalTotal(total);

        private static Lr2Beta3Gauge? originalGauge(BmsGaugeType type) => type switch
        {
            BmsGaugeType.Normal => Lr2Beta3Gauge.Normal,
            BmsGaugeType.Easy => Lr2Beta3Gauge.Easy,
            BmsGaugeType.Hard => Lr2Beta3Gauge.Hard,
            BmsGaugeType.Hazard => Lr2Beta3Gauge.Hazard,
            _ => null,
        };

        private static BmsRank originalRank(int rank) => rank is >= 0 and <= 3 ? (BmsRank)rank : BmsRank.Normal;

        private static int originalTotal(double? total) => total is >= 1 and <= int.MaxValue ? (int)total.Value : Lr2Beta3Options.DEFAULT_TOTAL;

        internal override double RatingWindowFor(BmsBeatmap beatmap)
            => Time.ToMilliseconds(Lr2Beta3Profile.GetTiming(originalRank(beatmap.Rank), false).HeadWindows.Entries.Single(window => window.Result == BmsResults.GREAT).Late);

        internal override (Chart Chart, SessionConfiguration Configuration, HoldPresentationMapping HoldPresentation) Compile(BmsHitObject[] objects, KeyChart source, BmsBeatmap beatmap,
                                                                                    Func<IEnumerable<KeySoundMarker>> collectKeySoundMarkers)
        {
            var native = Lr2Beta3Profile.Create(source,
                new Lr2Beta3Options(originalRank(beatmap.Rank), Total: originalTotal(beatmap.Total)));
            return (native.Chart, native.Configuration with
            {
                Health = BmsEngineGauge.CreateDefault(objects, native.Chart.ScorePlan, this),
                // The host's unquantised chart or practice endpoint also gates completion.
                IsComplete = context => context.NotesRetired && context.Time >= source.EndTime,
            }, native.HoldPresentation!);
        }

        internal override SessionConfiguration ConfigureSession(BmsEngineChart compiled, BmsJudgementAlgorithm? algorithm, HealthConfiguration health)
            => compiled.Configuration with { Health = health };

        internal override HitWindows CreateHitWindows(BmsHitObject source, NoteTiming timing, PartId part)
            => part == NoteParts.TAIL
                ? new BmsHitWindows(timing.TailWindows!, timing.TailDeadline, this)
                : new BmsHitWindows(timing.HeadWindows, timing.HeadDeadline, this);

        internal override double FrameworkWindowFor(TimingWindows windows, long deadline, HitResult result)
        {
            if (result != HitResult.Ok)
                return base.FrameworkWindowFor(windows, deadline, result);

            var window = windows.Entries.FirstOrDefault(entry => entry.Result == BmsResults.BAD);
            return Time.ToMilliseconds(Math.Max(0, Math.Min(-window.Early, window.Late)));
        }

        protected override IEnumerable<RulesetBeatmapAttribute> TimingAttributes(BmsDifficultyInfo original, BmsDifficultyInfo adjusted)
        {
            // The saved difficulty encodes EXRANK in place of RANK; only the decoded chart has both.
            if (original.ExRank == null)
            {
                var rank = originalRank(original.Rank);
                var timing = Lr2Beta3Profile.GetTiming(rank, true);
                yield return new RulesetBeatmapAttribute(BmsStrings.DifficultyAttributeLabel("rank"), BmsStrings.DifficultyAttributeAcronym("rank").ToString(), original.Rank, (int)rank, 4)
                {
                    Description = BmsStrings.RankDescription((int)rank),
                    AdditionalMetrics = [.. timing.HeadWindows.Entries.Where(window => window.Result != BmsResults.EMPTY_POOR)
                        .Select(window => new RulesetBeatmapAttribute.AdditionalMetric(BmsStrings.ResultJudgement(HitResultFor(window.Result)),
                            BmsStrings.TimingWindow(Time.ToMilliseconds(window.Early), Time.ToMilliseconds(window.Late)), BmsHitResultColours.ForHitResult(HitResultFor(window.Result))))],
                };
            }
        }
    }
}
