using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using osu.Framework.Extensions;
using osu.Framework.IO.Stores;
using osu.Game.Extensions;
using osu.Game.IO.Archives;
using osu.Game.IO.Serialization;
using osu.Game.Models;
using osu.Game.Replays;
using osu.Game.Rulesets.BmsRuleset.BmsParser;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Configuration;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Mods;
using osu.Game.Rulesets.BmsRuleset.IO.Input;
using osu.Game.Rulesets.Replays;
using osu.Game.Scoring;

namespace osu.Game.Rulesets.BmsRuleset.Gameplay.Replays;

public static class BmsReplayArchive
{
    public const string FILENAME = "replay.osr";
    public const int CURRENT_VERSION = 5;

    public static ArchiveReader Create(Score score)
        => new ByteArrayArchiveReader(createReplayData(score), FILENAME);

    public static ArchiveReader Create(Score score, out string hash)
    {
        var replayData = createReplayData(score);
        hash = computeHash(replayData);
        return new ByteArrayArchiveReader(replayData, FILENAME);
    }

    public static string ComputeHash(Score score) => computeHash(createReplayData(score));

    private static string computeHash(byte[] replayData)
    {
        using var stream = new MemoryStream(replayData);
        return stream.ComputeSHA2Hash();
    }

    private static byte[] createReplayData(Score score)
    {
        var frames = operationFrames(score.Replay.Frames.OfType<BmsReplayFrame>());
        using var stream = new MemoryStream();
        using (var gzip = new GZipStream(stream, CompressionLevel.Optimal, leaveOpen: true))
            gzip.Write(Encoding.UTF8.GetBytes(new Payload
            {
                Version = BmsReplayFrame.GetVersion(score.Replay),
                Algorithm = BmsReplayFrame.GetAlgorithm(score.Replay),
                Frames = frames.Select(frame => new InputFrame(frame.Time, frame.Actions.ToArray())).ToArray(),
            }.Serialize()));
        return stream.ToArray();
    }

    public static Score ReadScore(ScoreInfo scoreInfo, IResourceStore<byte[]> store)
    {
        var score = new Score { ScoreInfo = scoreInfo };
        var replayFile = scoreInfo.Files.FirstOrDefault(f => f.Filename == FILENAME);
        if (replayFile == null)
            return score;

        using var source = store.GetStream(replayFile.File.GetStoragePath());
        if (source == null)
            return score;

        using var bytes = new MemoryStream();
        source.CopyTo(bytes);
        if (bytes.Length == 0)
            return score;

        var data = bytes.ToArray();
        using Stream input = data.Length >= 2 && data[0] == 0x1f && data[1] == 0x8b
            ? new GZipStream(new MemoryStream(data), CompressionMode.Decompress)
            : new MemoryStream(data);
        using var reader = new StreamReader(input, Encoding.UTF8);
        var json = reader.ReadToEnd();
        var payload = json.Deserialize<Payload>() ?? new Payload();
        var version = payload.Version;
        var algorithm = payload.Algorithm;
        // Old archives contribute input only; their result ledgers are never restored.
        var frames = (payload.Frames ?? []).OfType<InputFrame>().Where(frame => frame.Time != -1000000000)
            .Select(frame => new BmsReplayFrame(frame.Time, frame.Actions ?? []));

        var operations = operationFrames(frames).ToList<ReplayFrame>();
        if (version < 5 && scoreInfo.BeatmapInfo is { Ruleset.ShortName: Constant.SHORT_NAME, Hash.Length: >= 2 } beatmapInfo
                        && store.Get(new RealmFile { Hash = beatmapInfo.Hash }.GetStoragePath()) is { } chart)
        {
            // Historical issue: pre-v5 native charts had an artificial lead-in before mods.
            // Remove it from imported inputs and upgrade their version to prevent repeated compensation.
            var decisions = scoreInfo.Mods.OfType<BmsModBranchReplay>().FirstOrDefault()?.Decisions.Value;
            var selector = string.IsNullOrWhiteSpace(decisions)
                ? null
                : BmsChartParser.CreateReplayDecisionSelector(BmsChartParser.DeserialiseBranchDecisions(decisions));
            var objects = BmsChartParser.Parse(BmsChartParser.ReadAllLines(chart), beatmapInfo.Path, selector).HitObjects;
            var offset = objects.Count > 0 ? Math.Max(0, 2000 - objects[0].StartTime) : 0;
            foreach (var frame in operations)
                frame.Time -= offset;
            version = 5;
        }

        if (operations.Count > 0)
        {
            var first = (BmsReplayFrame)operations[0];
            operations[0] = new BmsReplayFrame(first.Time, first.Actions.ToArray()) { Version = version, Algorithm = algorithm };
        }

        score.Replay = new Replay
        {
            Frames = operations,
        };
        scoreInfo.HitEvents = [];
        return score;
    }

    private static IEnumerable<BmsReplayFrame> operationFrames(IEnumerable<BmsReplayFrame> frames)
    {
        var inputs = frames.OrderBy(frame => frame.Time).ToArray();
        BmsReplayFrame? previous = null;
        for (var i = 0; i < inputs.Length; i++)
        {
            var frame = inputs[i];
            if (!double.IsFinite(frame.Time))
                throw new InvalidDataException("Invalid BMS replay timestamp.");

            if (previous == null || i + 1 == inputs.Length
                                 || frame.Actions.Count != previous.Actions.Count || !frame.Actions.All(previous.Actions.Contains))
                yield return frame;

            previous = frame;
        }
    }

    private sealed record InputFrame(double Time, BmsAction[]? Actions);

    private class Payload
    {
        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Include)]
        public int Version { get; init; }

        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Include)]
        public BmsJudgementAlgorithm Algorithm { get; init; }

        public InputFrame?[]? Frames { get; init; }
    }
}
