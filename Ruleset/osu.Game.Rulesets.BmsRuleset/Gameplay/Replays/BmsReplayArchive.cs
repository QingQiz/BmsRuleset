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
using EngineTime = RhythmEngine.Core.Time;

namespace osu.Game.Rulesets.BmsRuleset.Gameplay.Replays;

public static class BmsReplayArchive
{
    public const string FILENAME = "replay.osr";
    public const int CURRENT_VERSION = 6;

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
        var payload = new Payload<long>
        {
            Version = CURRENT_VERSION,
            Algorithm = BmsReplayFrame.GetAlgorithm(score.Replay),
            Frames = frames.Select(frame => new InputFrame<long>(EngineTime.FromMilliseconds(frame.Time), frame.Actions.ToArray())).ToArray(),
        };
        using var stream = new MemoryStream();
        using (var gzip = new GZipStream(stream, CompressionLevel.Optimal, leaveOpen: true))
            gzip.Write(Encoding.UTF8.GetBytes(payload.Serialize()));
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
        var payload = json.Deserialize<Payload<double>>() ?? new Payload<double>();
        var inputs = (payload.Frames ?? []).OfType<InputFrame<double>>();
        List<ReplayFrame> operations;
        if (payload.Version < 6)
        {
            // Sort before rounding so inputs landing on one tick retain their original order.
            var frames = inputs.Where(frame => frame.Time != -1000000000).Select(frame => new BmsReplayFrame(frame.Time, frame.Actions ?? []));
            operations = operationFrames(frames).ToList<ReplayFrame>();
            var offset = payload.Version < 5 ? legacyLeadIn(scoreInfo, store) : 0;
            foreach (var frame in operations)
                frame.Time = EngineTime.ToMilliseconds(EngineTime.FromMilliseconds(frame.Time - offset));
        }
        else
        {
            var frames = inputs.Select(frame => new BmsReplayFrame(decodeTick(frame.Time), frame.Actions ?? []));
            operations = operationFrames(frames).ToList<ReplayFrame>();
        }

        if (operations.Count > 0)
            ((BmsReplayFrame)operations[0]).Algorithm = payload.Algorithm;

        score.Replay = new Replay { Frames = operations };
        // Historical result ledgers are never restored. Rejudge the imported operations.
        scoreInfo.HitEvents = [];
        return score;
    }

    private static double legacyLeadIn(ScoreInfo scoreInfo, IResourceStore<byte[]> store)
    {
        // Pre-v5 native charts added a lead-in before mods, based on the recorded branch.
        if (scoreInfo.BeatmapInfo is not { Ruleset.ShortName: Constant.SHORT_NAME, Hash.Length: >= 2 } beatmapInfo
            || store.Get(new RealmFile { Hash = beatmapInfo.Hash }.GetStoragePath()) is not { } chart)
            return 0;

        var decisions = scoreInfo.Mods.OfType<BmsModBranchReplay>().FirstOrDefault()?.Decisions.Value;
        var selector = string.IsNullOrWhiteSpace(decisions)
            ? null
            : BmsChartParser.CreateReplayDecisionSelector(BmsChartParser.DeserialiseBranchDecisions(decisions));
        var objects = BmsChartParser.Parse(BmsChartParser.ReadAllLines(chart), beatmapInfo.Path, selector).HitObjects;
        return objects.Count > 0 ? Math.Max(0, 2000 - objects[0].StartTime) : 0;
    }

    private static double decodeTick(double tick)
    {
        var time = tick / 1000;
        if (!double.IsFinite(tick) || tick != EngineTime.FromMilliseconds(time))
            throw new InvalidDataException("Invalid BMS replay microsecond timestamp.");
        return time;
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

    /// <param name="Time">Integer song microseconds in v6, original milliseconds in earlier archives.</param>
    /// <param name="Actions">Held actions in dispatch order, empty when omitted.</param>
    private sealed record InputFrame<T>(T Time, BmsAction[]? Actions);

    private class Payload<T>
    {
        /// <summary>Archive layout and timestamp units. Missing in the earliest archives.</summary>
        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Include)]
        public int Version { get; init; }

        /// <summary>Recorded candidate selection, defaulting to Combo.</summary>
        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Include)]
        public BmsJudgementAlgorithm Algorithm { get; init; }

        /// <summary>Recorded action states in playback order, absent on empty legacy scores.</summary>
        public InputFrame<T>?[]? Frames { get; init; }
    }
}
