using System;
using System.Linq;
using NUnit.Framework;
using osu.Framework.Testing;
using osu.Game.Beatmaps;
using osu.Game.IO;
using osu.Game.Rulesets.BmsRuleset.Beatmaps;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Configuration;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Replays;
using osu.Game.Rulesets.BmsRuleset.UI.Gameplay;
using osu.Game.Rulesets.BmsRuleset.UI.Gameplay.Components;
using osu.Game.Tests.Visual;

namespace osu.Game.Rulesets.BmsRuleset.Tests.Visualize;

[HeadlessTest]
public partial class TestSceneBmsLabyrinthVisibility : BmsPlayerTestScene
{
    private BmsRulesetConfigManager config => (BmsRulesetConfigManager)RulesetConfigs.GetConfigFor(new BmsRuleset())!;

    protected override TestPlayer CreatePlayer(Ruleset ruleset)
        => CreateBmsPlayer(beatmap => new BmsAutoGenerator(beatmap).Generate().Frames.ToList());

    protected override IBeatmap CreateBeatmap(RulesetInfo ruleset)
    {
        const string resource_name = "osu.Game.Rulesets.BmsRuleset.Tests.Resources.bms_test_songs._trange_Attraktor._00_strange_labyrinth.bms";
        using var stream = GetType().Assembly.GetManifestResourceStream(resource_name)!;
        using var reader = new LineBufferedReader(stream);
        var decoded = new BmsBeatmapDecoder().Decode(reader);
        var beatmap = (BmsBeatmap)new BmsBeatmapConverter(decoded, new BmsRuleset()).Convert();
        BmsTestBeatmaps.SetupBeatmapInfo(beatmap, ruleset, bpm: 145);
        return beatmap;
    }

    [Test]
    public void SpeedSettingUpdatesTheMazeInTheLoadedPlayer()
    {
        const double chart_time = 22200;
        AddStep("load with invisible notes", () =>
        {
            config.SetValue(BmsRulesetSetting.ScrollSpeed, BmsRulesetConfigManager.DEFAULT_SCROLL_SPEED);
            config.SetValue(BmsRulesetSetting.ShowInvisibleNotes, true);
            LoadPlayer();
        });
        AddUntilStep("player loaded", () => Player.IsLoaded && Player.LoadedBeatmapSuccessfully);
        AddStep("pause in measure 46", () =>
        {
            Player.GameplayClockContainer.Stop();
            Player.GameplayClockContainer.Seek(chart_time);
        });
        AddUntilStep("clock at maze", () => Math.Abs(Playfield.ScrollController.DisplayTime - chart_time) < 0.001);
        AddAssert("later maze rows have entered the window", () => Playfield.ScrollController.TimelineEndTime > 27000);
        AddStep("match the reference recording's HI-SPEED 2.31 at BPM 145", () =>
        {
            // beatoraja moves one measure through HI-SPEED lane heights. Both clients use BPM 145 here.
            var fullLaneDuration = 4 * 60000 / (145 * 2.31);
            config.SetValue(BmsRulesetSetting.ScrollSpeed,
                BmsGameplayScrollController.MAX_TIME_RANGE * Playfield.ScrollController.ScrollRangeScale / fullLaneDuration);
        });
        AddUntilStep("only the three reference chords are visible", () =>
        {
            var visible = Playfield.AllColumnAliveObjects().Where(d => d.IsPresent && d.HitObject.StartTime >= chart_time)
                                   .Select(d => Math.Round(d.HitObject.StartTime)).Order();
            return visible.SequenceEqual([22476, 22476, 22890, 22890, 23304, 23304]);
        });
        AddAssert("only the outer lanes contain the maze walls", () => Playfield.Stage.Columns.Cast<BmsColumn>()
            .OrderBy(c => c.Index).Select(c => c.InvisibleNoteLayer?.Markers.Count ?? 0).SequenceEqual([0, 10, 5, 0, 0, 0, 5, 10]));
    }

    [TearDownSteps]
    public void RestoreSettings()
    {
        AddStep("restore settings", () =>
        {
            config.SetValue(BmsRulesetSetting.ScrollSpeed, BmsRulesetConfigManager.DEFAULT_SCROLL_SPEED);
            config.SetValue(BmsRulesetSetting.ShowInvisibleNotes, false);
        });
    }
}
