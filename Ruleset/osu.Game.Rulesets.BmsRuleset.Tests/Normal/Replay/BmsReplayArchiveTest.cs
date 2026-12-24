#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using Newtonsoft.Json.Linq;
using RhythmEngine.Core;
using RhythmEngine.Profiles.Bms;
using osu.Framework.IO.Stores;
using osu.Game.Extensions;
using osu.Game.Models;
using osu.Game.Rulesets.BmsRuleset.Beatmaps;
using osu.Game.Rulesets.BmsRuleset.Beatmaps.Objects;
using osu.Game.Rulesets.BmsRuleset.BmsParser;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Configuration;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Mods;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Mods.Gauge;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Replays;
using osu.Game.Rulesets.BmsRuleset.IO.Input;
using osu.Game.Rulesets.BmsRuleset.Tests.Normal.Gameplay.Judgement;
using osu.Game.Rulesets.BmsRuleset.Tests.Visualize;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;

namespace osu.Game.Rulesets.BmsRuleset.Tests.Normal.Replay;

[TestFixture]
public class BmsReplayArchiveTest
{
    private static Score createScore() => new()
    {
        Replay = { Frames = [new BmsReplayFrame(1234.125, BmsAction.Key1)] },
    };

    [Test]
    public void TestArchiveContainsOnlyOperations()
    {
        var original = createScore();
        original.Replay.Frames =
        [
            new BmsReplayFrame(0),
            new BmsReplayFrame(20),
            new BmsReplayFrame(1000.125, BmsAction.Key1),
            new BmsReplayFrame(1020.125, BmsAction.Key1),
            new BmsReplayFrame(1020.125),
            new BmsReplayFrame(1020.125, BmsAction.Key1),
            new BmsReplayFrame(900, BmsAction.Key1),
            new BmsReplayFrame(950, BmsAction.Key1),
        ];
        var restored = BmsTestReplayArchive.RoundTrip(original, json =>
        {
            var payload = JObject.Parse(json);
            var frames = (JArray)payload["frames"]!;
            Assert.Multiple(() =>
            {
                Assert.That(frames, Has.Count.EqualTo(4));
                Assert.That(payload.Properties().Select(property => property.Name), Is.EquivalentTo(new[] { "version", "algorithm", "frames" }));
                Assert.That(payload.Value<int>("version"), Is.EqualTo(BmsReplayArchive.CURRENT_VERSION));
                Assert.That(frames.OfType<JObject>().All(frame => frame.Properties().All(property => property.Name is "time" or "actions")), Is.True);
            });
            return json;
        });
        Assert.That(restored.Replay.Frames.Select(frame => frame.Time), Is.EqualTo(new[] { 0, 900, 1020.125, 1020.125 }));
        Assert.That(restored.Replay.Frames.Cast<BmsReplayFrame>().Select(frame => frame.Actions.Count), Is.EqualTo(new[] { 0, 1, 0, 1 }));
    }

    [Test]
    public void TestLegacyOffsetIsAppliedOnce([Values(0, 1, 2, 3, 4, 5)] int version)
    {
        const string chart = "#BPM 120\n#LNTYPE 1\n#00051:0101\n#00411:01";
        var beatmap = BmsTestBeatmaps.CreateBeatmapFromChart(chart);
        var offset = version < 5 ? 2000 : 0;
        var original = new Score
        {
            Replay = { Frames =
            [
                new BmsReplayFrame(offset - 1000) { Version = version, Algorithm = BmsJudgementAlgorithm.Duration },
                new BmsReplayFrame(offset, BmsAction.Key1),
                new BmsReplayFrame(offset + 500, BmsAction.Key1),
            ] },
        };
        var restored = BmsTestReplayArchive.RoundTrip(original.DeepClone(), json =>
        {
            var payload = JObject.Parse(json);
            Assert.That(payload.Value<int>("version"), Is.EqualTo(version));
            if (version == 0) payload.Remove("version");
            return payload.ToString();
        });
        Assert.That(BmsReplayFrame.GetVersion(restored.Replay), Is.EqualTo(version));
        var corrected = BmsTestReplayArchive.RoundTrip(restored, chart: chart);
        var exported = BmsTestReplayArchive.RoundTrip(corrected.DeepClone(), chart: chart);
        Assert.Multiple(() =>
        {
            Assert.That(corrected.Replay.Frames.Select(frame => frame.Time), Is.EqualTo(new[] { -1000d, 0, 500 }));
            Assert.That(restored.Replay.Frames[0].Time, Is.EqualTo(offset - 1000));
            Assert.That(BmsReplayFrame.GetVersion(exported.Replay), Is.EqualTo(5));
            Assert.That(BmsReplayFrame.GetAlgorithm(exported.Replay), Is.EqualTo(BmsJudgementAlgorithm.Duration));
            Assert.That(exported.Replay.Frames.Select(frame => frame.Time), Is.EqualTo(new[] { -1000d, 0, 500 }));
        });

        foreach (var note in beatmap.HitObjects)
            note.ApplyDefaults(beatmap.ControlPointInfo, beatmap.Difficulty);
        var result = BmsReplaySimulation.Run(beatmap, corrected.Replay, new ScoreInfo());
        Assert.That(result.Judgements.SelectMany(entry => entry.TimingObservations).Last().ActualTime, Is.EqualTo(500));
    }

    [TestCase("#00011:01", 2000)]
    [TestCase("#00011:0001", 1000)]
    [TestCase("#00111:01", 0)]
    [TestCase("#00211:01", 0)]
    [TestCase("#000D1:01\n#00011:0001", 2000)]
    [TestCase("#RANDOM 2\n#IF 1\n#00011:01\n#ENDIF\n#IF 2\n#00011:0001\n#ENDIF\n#ENDRANDOM", 1000)]
    public void TestLegacyOffsetUsesNativeTimingBeforeMods(string objects, double expectedOffset)
    {
        var original = new Score
        {
            ScoreInfo = { Ruleset = new BmsRuleset().RulesetInfo, Mods = [new BmsModNoMine(), new BmsModBranchReplay { Decisions = { Value = "2:2" } }] },
            Replay = { Frames = [new BmsReplayFrame(3000) { Version = 4 }] },
        };
        var restored = BmsTestReplayArchive.RoundTrip(original, chart: $"#BPM 120\n{objects}");
        Assert.That(restored.Replay.Frames[0].Time, Is.EqualTo(3000 - expectedOffset));
    }

    [Test]
    public void TestBranchDecisionsSurviveScoreCloneAndArchive()
    {
        var original = createScore();
        original.ScoreInfo.Ruleset = new BmsRuleset().RulesetInfo;
        original.ScoreInfo.Mods = [new BmsModBranchReplay { Decisions = { Value = "2:2,3:1" } }];

        var restored = BmsTestReplayArchive.RoundTrip(original.DeepClone());

        Assert.That(restored.ScoreInfo.Mods.OfType<BmsModBranchReplay>().Single().Decisions.Value, Is.EqualTo("2:2,3:1"));
    }

    [Test]
    public void TestArchiveReadsOnlyOperationsInTimeOrder()
    {
        var original = createScore();
        original.Replay.Frames =
        [
            new BmsReplayFrame(0),
            new BmsReplayFrame(1000, BmsAction.Key1),
            new BmsReplayFrame(2500, BmsAction.Key1),
            new BmsReplayFrame(1500, BmsAction.Key1),
            new BmsReplayFrame(2000, BmsAction.Key1),
            new BmsReplayFrame(3000),
        ];
        var restored = BmsTestReplayArchive.RoundTrip(original);
        Assert.That(restored.Replay.Frames.Select(frame => frame.Time), Is.EqualTo(new[] { 0, 1000, 3000 }));
    }

    [Test]
    public void TestAlgorithmAndCourseGaugeSurviveScoreClone([Values] BmsJudgementAlgorithm algorithm)
    {
        var original = createScore();
        original.Replay.Frames = [new BmsReplayFrame(1234.125, BmsAction.Key1) { Algorithm = algorithm }, new BmsReplayFrame(5000.375, BmsAction.Key1)];
        original.ScoreInfo.Ruleset = new BmsRuleset().RulesetInfo;
        original.ScoreInfo.Mods = [new BmsModClassGauge
        {
            GaugeProfileFamily = { Value = BmsGaugeProfileFamily.Lr2 },
            InitialHealth = { Value = 0.4 },
        }];
        var restored = BmsTestReplayArchive.RoundTrip(original.DeepClone());
        Assert.That(restored.Replay.Frames[0].IsEquivalentTo(original.Replay.Frames[0]), Is.True);
        Assert.That(restored.Replay.Frames[^1].Time, Is.EqualTo(5000.375));
        var gauge = restored.ScoreInfo.Mods.OfType<BmsModClassGauge>().Single();
        Assert.Multiple(() =>
        {
            Assert.That(BmsReplayFrame.GetAlgorithm(restored.Replay), Is.EqualTo(algorithm));
            Assert.That(gauge.GaugeProfileFamily.Value, Is.EqualTo(BmsGaugeProfileFamily.Lr2));
            Assert.That(gauge.InitialHealth.Value, Is.EqualTo(0.4));
        });
    }

    [Test]
    public void TestAllActionsAndSameTimestampSequenceRoundTrip()
    {
        var original = createScore();
        original.Replay.Frames = [new BmsReplayFrame(-1234.375)];
        foreach (var action in Enum.GetValues<BmsAction>())
        {
            original.Replay.Frames.Add(new BmsReplayFrame(1000.125, action));
            original.Replay.Frames.Add(new BmsReplayFrame(1000.125));
        }
        var restored = BmsTestReplayArchive.RoundTrip(original);
        Assert.That(restored.Replay.Frames, Has.Count.EqualTo(original.Replay.Frames.Count));
        Assert.That(restored.Replay.Frames.Zip(original.Replay.Frames).All(pair => pair.First.IsEquivalentTo(pair.Second)), Is.True);
    }

    [Test]
    public void AllLayoutActionsReachTheirOriginalLaneAndDirectionAfterArchiving()
    {
        var covered = new HashSet<BmsAction>();
        foreach (var variant in BmsKeyBindingConfiguration.AvailableVariants)
        {
            var beatmap = new BmsBeatmap { LayoutVariant = (BmsLayoutVariant)variant };
            var held = new List<BmsAction> { BmsAction.IncreaseScrollSpeed, BmsAction.DecreaseScrollSpeed };
            var presses = new List<InputEvent>();
            for (var column = 0; column < beatmap.TotalColumns; column++)
            {
                var note = new BmsNote { Beatmap = beatmap, Column = column, StartTime = 1000.125 };
                note.ApplyDefaults(beatmap.ControlPointInfo, beatmap.Difficulty);
                beatmap.HitObjects.Add(note);
                var action = BmsKeyBindingConfiguration.ActionForColumn(beatmap.LayoutVariant, column)!.Value;
                held.Add(action);
                presses.Add(new InputEvent(1_000_125, column, true));
                if (BmsKeyBindingConfiguration.ReverseScratchAction(action) is { } reverse)
                {
                    held.Add(reverse);
                    presses.Add(new InputEvent(1_000_125, column, true, 1));
                }
            }

            var original = new Score
            {
                Replay = { Frames = [new BmsReplayFrame(0), new BmsReplayFrame(1000.125, held.ToArray()), new BmsReplayFrame(1200.875)] },
            };
            var restored = BmsTestReplayArchive.RoundTrip(original);
            var archived = restored.Replay.Frames.Cast<BmsReplayFrame>().Single(frame => frame.Actions.Count > 0);
            Assert.That(archived.Actions, Is.EqualTo(held), $"Recorded actions in {beatmap.LayoutVariant}");
            covered.UnionWith(archived.Actions);
            var output = new BmsRecordingJudgementOutput();
            var inputs = new List<InputEvent>();
            var engine = new BmsJudgementEngine(new BmsEngineChart(beatmap), _ => output,
                stateChanged: frame => inputs.AddRange(frame.Inputs.Select(dispatch => dispatch.Input)));
            BmsReplaySimulation.AdvanceTo(beatmap, new BmsReplayInput(restored.Replay), [], engine, 1200.875, null);

            var releases = presses.Select(input => input with { Time = 1_200_875, Pressed = false });
            Assert.That(inputs, Is.EqualTo(presses.Concat(releases)), $"Layout {beatmap.LayoutVariant}");
        }

        Assert.That(covered, Is.EquivalentTo(Enum.GetValues<BmsAction>()));
    }

    [TestCase(1, false)]
    [TestCase(2, true)]
    [TestCase(3, true)]
    [TestCase(4, true)]
    public void TestOldArchivesImportOnlyInputs(int version, bool compressed)
    {
        var payload = new JObject
        {
            ["version"] = version,
            ["has_received_all_frames"] = true,
            ["frames"] = new JArray
            {
                new JObject { ["time"] = -1000000000, ["actions"] = new JArray(), ["branch_decisions"] = "2:1" },
                new JObject
                {
                    ["time"] = 0, ["actions"] = new JArray(), ["judgement_algorithm"] = 1,
                    ["header"] = "unused old statistics header",
                    ["includes_generated_inputs"] = true, ["course_gauge_mode"] = true,
                    ["gauge_profile_family"] = 1, ["initial_gauge_states"] = new JArray(),
                },
                new JObject { ["time"] = 20, ["actions"] = new JArray() },
                new JObject { ["time"] = 1000.125, ["actions"] = new JArray((int)BmsAction.Key1) },
                new JObject { ["time"] = 1020.125, ["actions"] = new JArray((int)BmsAction.Key1) },
                new JObject { ["time"] = 1020.125, ["actions"] = new JArray() },
                new JObject { ["time"] = 1020.125, ["actions"] = new JArray((int)BmsAction.Key1) },
                new JObject { ["time"] = 5000.375, ["actions"] = new JArray((int)BmsAction.Key1) },
            },
            ["judgement_events"] = "deliberately not a judgement ledger",
            ["gauge_history"] = "deliberately not a gauge history",
        };
        var restored = read(encode(payload.ToString(), compressed));
        var frames = restored.Replay.Frames.Cast<BmsReplayFrame>().ToArray();
        Assert.Multiple(() =>
        {
            Assert.That(frames.Select(frame => frame.Time), Is.EqualTo(new[] { 0, 1000.125, 1020.125, 1020.125, 5000.375 }));
            Assert.That(restored.ScoreInfo.Mods, Is.Empty);
            Assert.That(BmsReplayFrame.GetAlgorithm(restored.Replay), Is.EqualTo(BmsJudgementAlgorithm.Combo));
            Assert.That(BmsReplayFrame.GetVersion(restored.Replay), Is.EqualTo(version));
            Assert.That(restored.ScoreInfo.HitEvents, Is.Empty);
        });
    }

    [Test]
    public void TestEmptyOldArchiveNeedsNoStatisticsOrFrameFields()
    {
        var restored = read("""{"version":1,"has_received_all_frames":true}"""u8.ToArray());
        Assert.That(restored.Replay.Frames, Is.Empty);
        Assert.That(restored.ScoreInfo.HitEvents, Is.Empty);
    }

    [Test]
    public void TestAlgorithmParticipatesInArchiveHash()
    {
        var original = createScore();
        var hash = BmsReplayArchive.ComputeHash(original);
        var first = (BmsReplayFrame)original.Replay.Frames[0];
        original.Replay.Frames[0] = new BmsReplayFrame(first.Time, first.Actions.ToArray()) { Algorithm = BmsJudgementAlgorithm.Duration };
        Assert.That(BmsReplayArchive.ComputeHash(original), Is.Not.EqualTo(hash));
    }

    [Test]
    public void TestReadScoreClearsStaleDerivedTiming()
    {
        using var archive = BmsReplayArchive.Create(createScore());
        var info = new ScoreInfo
        {
            HitEvents = [new HitEvent(0, 1, HitResult.Perfect, new BmsNote { StartTime = 1000 }, null, null)],
        };
        var restored = read(archive.Get(BmsReplayArchive.FILENAME), info);
        Assert.That(restored.ScoreInfo.HitEvents, Is.Empty);
    }

    [Test]
    public void TestArchiveHashIsItsContentHash()
    {
        var original = createScore();
        using var archive = BmsReplayArchive.Create(original, out var hash);
        var content = archive.Get(BmsReplayArchive.FILENAME);
        Assert.That(hash, Is.EqualTo(Convert.ToHexString(SHA256.HashData(content)).ToLowerInvariant()));
        Assert.That(BmsReplayArchive.ComputeHash(original), Is.EqualTo(hash));
        ((BmsReplayFrame)original.Replay.Frames[0]).Actions.Add(BmsAction.Key2);
        Assert.That(BmsReplayArchive.ComputeHash(original), Is.Not.EqualTo(hash));
        Assert.That(archive.Filenames.Single(), Is.EqualTo(BmsReplayArchive.FILENAME));
        Assert.That(content.Take(2), Is.EqualTo(new byte[] { 0x1f, 0x8b }));
    }

    private static Score read(byte[] content, ScoreInfo? info = null)
    {
        var file = new RealmFile { Hash = "abcdef" };
        info ??= new ScoreInfo();
        info.Files.Add(new RealmNamedFileUsage(file, BmsReplayArchive.FILENAME));
        using var store = new TestResourceStore(file.GetStoragePath(), content);
        return BmsReplayArchive.ReadScore(info, store);
    }

    private static byte[] encode(string json, bool compressed)
    {
        var bytes = Encoding.UTF8.GetBytes(json);
        if (!compressed)
            return bytes;
        using var stream = new MemoryStream();
        using (var gzip = new GZipStream(stream, CompressionLevel.Optimal, leaveOpen: true))
            gzip.Write(bytes);
        return stream.ToArray();
    }

    private sealed class TestResourceStore(string filename, byte[] content) : IResourceStore<byte[]>
    {
        public byte[] Get(string name) => name == filename ? content : null!;
        public Stream GetStream(string name) => new MemoryStream(Get(name));
        public Task<byte[]> GetAsync(string name, CancellationToken cancellationToken = default) => Task.FromResult(Get(name));
        public IEnumerable<string> GetAvailableResources() => [filename];
        public void Dispose()
        {
        }
    }
}
