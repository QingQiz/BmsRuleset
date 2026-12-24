using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using NUnit.Framework;
using osu.Framework.Audio;
using osu.Framework.Bindables;
using osu.Framework.Testing;
using osu.Game.Beatmaps;
using osu.Game.Rulesets.BmsRuleset.Beatmaps;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Objects.Types;
using osu.Game.Rulesets.UI;
using osu.Game.Seasonal;
using osu.Game.Tests.Beatmaps;
using osu.Game.Tests.Visual;

namespace osu.Game.Rulesets.BmsRuleset.Tests.Visualize;

[HeadlessTest]
public partial class TestSceneBmsSeasonalLighting : OsuTestScene
{
    [Test]
    public void SwitchingToBmsClearsLightingAndSwitchingBackRestoresIt()
    {
        var working = new Bindable<WorkingBeatmap>();
        var lighting = new MainMenuSeasonalLighting();
        var objects = typeof(MainMenuSeasonalLighting).GetField("hitObjects", BindingFlags.Instance | BindingFlags.NonPublic)!;
        WorkingBeatmap standard = null!;
        LightingBeatmap bms = null!;

        AddStep("load seasonal lights with a positioned beatmap", () =>
        {
            using var rulesets = new LightingRulesetStore();
            standard = new LightingBeatmap(new TestBeatmap(rulesets.GetRuleset(0)!), Audio);
            standard.LoadTrack();
            working.Value = standard;
            Child = new DependencyProvidingContainer
            {
                CachedDependencies = [(typeof(IBindable<WorkingBeatmap>), working), (typeof(RulesetStore), rulesets)],
                Child = lighting,
            };
        });
        AddUntilStep("lights have objects", () => objects.GetValue(lighting) is List<HitObject> { Count: > 0 });
        AddStep("switch to BMS", () =>
        {
            var source = BmsBeatmapDecoder.DecodeBytes("#BPM 120\n#00111:01"u8.ToArray(), new BeatmapInfo(new BmsRuleset().RulesetInfo));
            bms = new LightingBeatmap(source, Audio);
            bms.LoadTrack();
            working.Value = bms;
        });
        AddAssert("BMS is never requested as osu!standard", () => !bms.ConversionRequested);
        AddAssert("previous lighting cleared", () => objects.GetValue(lighting) is List<HitObject> { Count: 0 });
        AddStep("switch back", () => working.Value = standard);
        AddUntilStep("lights have objects again", () => objects.GetValue(lighting) is List<HitObject> { Count: > 0 });
    }

    // The test host has no osu!standard assembly. Model its position requirement at the conversion boundary.
    private sealed class LightingRulesetStore : RulesetStore
    {
        public override IEnumerable<RulesetInfo> AvailableRulesets { get; } = [new RulesetInfo { OnlineID = 0, ShortName = "osu" }];
    }

    private sealed class LightingBeatmap(IBeatmap source, AudioManager audio) : TestWorkingBeatmap(source, audioManager: audio)
    {
        public bool ConversionRequested { get; private set; }

        public override IBeatmap GetPlayableBeatmap(IRulesetInfo ruleset, IReadOnlyList<Mod> mods, CancellationToken token)
        {
            ConversionRequested = true;
            if (Beatmap.HitObjects.Any(h => h is not IHasPosition))
                throw new BeatmapInvalidForRulesetException("The seasonal lights require positioned hit objects.");

            return Beatmap;
        }
    }
}
