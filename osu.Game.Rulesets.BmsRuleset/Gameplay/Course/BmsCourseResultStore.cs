using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Scoring.Gauge;
using osu.Game.Rulesets.BmsRuleset.UI.SongSelect.Lamp;
using osu.Game.Scoring;

namespace osu.Game.Rulesets.BmsRuleset.Gameplay.Course;

internal sealed class BmsCourseResultStore
{
    internal event Action<string>? Changed;

    private const int current_version = 0;
    private const string file_extension = ".json";

    /// <summary>Persisted history and its shared load, keyed by the hash stored in result filenames.</summary>
    private readonly Dictionary<string, CourseHistory> courses = new(StringComparer.Ordinal);
    private readonly object sync = new();
    private long lastFileTimestamp;

    internal string StorageDirectory { get; }

    internal BmsCourseResultStore(string storageDirectory)
    {
        StorageDirectory = storageDirectory;
        Directory.CreateDirectory(storageDirectory);
        indexPersistedFiles();
    }

    internal async Task<IReadOnlyList<BmsCourseResult>> GetHistoryAsync(string courseId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        CourseHistory history;
        Task loading;
        lock (sync)
        {
            if (!courses.TryGetValue(courseKeyFor(courseId), out var existing))
                return [];

            history = existing;
            if (history.Loading == null || history.Loading.IsFaulted)
            {
                var paths = history.Results.Where(entry => entry.Value == null).Select(entry => entry.Key).ToArray();
                history.Loading = paths.Length == 0 ? Task.CompletedTask : Task.Run(() => loadHistoryAsync(history, paths));
            }

            loading = history.Loading;
        }

        // Cancelling one view's request leaves the shared load available to the other view.
        await loading.WaitAsync(cancellationToken).ConfigureAwait(false);
        lock (sync)
            return history.Results.Values.OfType<BmsCourseResult>().ToArray();
    }

    private async Task loadHistoryAsync(CourseHistory history, string[] paths)
    {
        var loaded = new Dictionary<string, BmsCourseResult>(StringComparer.Ordinal);
        foreach (var path in paths)
        {
            try
            {
                await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete,
                    bufferSize: 4096, useAsync: true);
                var result = await JsonSerializer.DeserializeAsync<BmsCourseResult>(stream).ConfigureAwait(false);
                if (isValid(result))
                    loaded.Add(path, result with { SourcePath = path });
            }
            catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
            {
                BmsLogger.Error(e, $"Failed to read BMS course result {path}: {e.Message}");
            }
        }

        lock (sync)
        {
            foreach (var (path, result) in loaded)
            {
                // A result may have been deleted while its file was being read.
                if (history.Results.ContainsKey(path))
                    history.Results[path] = result;
            }
        }
    }

    internal void Record(string courseId, BmsCourseStatus status, ScoreRank? rank = null, ScoreInfo? score = null, BmsCourseAttemptData? attempt = null, BmsGaugeType? finalGaugeType = null)
        => record(courseId, status, rank, score, attempt, finalGaugeType);

    internal Task RecordAsync(string courseId, BmsCourseStatus status, ScoreRank? rank = null, ScoreInfo? score = null, BmsCourseAttemptData? attempt = null, BmsGaugeType? finalGaugeType = null)
        => Task.Run(() => record(courseId, status, rank, score, attempt, finalGaugeType));

    private void record(string courseId, BmsCourseStatus status, ScoreRank? rank, ScoreInfo? score, BmsCourseAttemptData? attempt, BmsGaugeType? finalGaugeType)
    {
        if (status == BmsCourseStatus.InProgress
            || (status == BmsCourseStatus.Aborted && score == null && attempt == null))
            return;

        attempt ??= new BmsCourseAttemptData();

        var result = status == BmsCourseStatus.Passed
            ? new BmsCourseResult(lampFor(finalGaugeType ?? attempt.GaugeType), rank is null or ScoreRank.F ? ScoreRank.A : rank, BmsCourseScoreData.From(score), attempt) { Version = current_version }
            : new BmsCourseResult(BmsLamp.Failed, ScoreRank.F, BmsCourseScoreData.From(score), attempt) { Version = current_version };

        var file = fileFor(courseId, result);
        writeAtomically(file, result);
        result = result with { SourcePath = file };

        lock (sync)
        {
            var courseKey = courseKeyFor(courseId);
            if (!courses.TryGetValue(courseKey, out var history))
                courses[courseKey] = history = new CourseHistory();

            history.Results.Add(file, isValid(result) ? result : null);
        }

        Changed?.Invoke(courseId);

        static BmsLamp lampFor(BmsGaugeType gaugeType) => gaugeType switch
        {
            BmsGaugeType.ExHardClass => BmsLamp.ExHardClear,
            BmsGaugeType.ExClass => BmsLamp.HardClear,
            _ => BmsLamp.Clear,
        };
    }

    internal bool Delete(string courseId, BmsCourseResult result)
    {
        lock (sync)
        {
            if (result.SourcePath is not { } path || !courses.TryGetValue(courseKeyFor(courseId), out var history)
                || !history.Results.ContainsKey(path) || !File.Exists(path))
                return false;

            File.Delete(path);
            history.Results.Remove(path);
        }

        Changed?.Invoke(courseId);
        return true;
    }

    private void indexPersistedFiles()
    {
        lock (sync)
        {
            foreach (var file in Directory.EnumerateFiles(StorageDirectory, $"*{file_extension}", SearchOption.TopDirectoryOnly))
            {
                var name = Path.GetFileNameWithoutExtension(file);
                var parts = name.Split('_');
                if (parts.Length < 6)
                    continue;

                var courseKey = parts[0];
                if (courseKey.Length != 64 || !courseKey.All(Uri.IsHexDigit))
                    continue;

                if (!courses.TryGetValue(courseKey, out var history))
                    courses[courseKey] = history = new CourseHistory();

                history.Results.Add(file, null);
            }
        }
    }

    private string fileFor(string courseId, BmsCourseResult result)
    {
        lock (sync)
        {
            var timestamp = Math.Max(DateTime.UtcNow.Ticks, lastFileTimestamp + 1);
            lastFileTimestamp = timestamp;
            var courseKey = courseKeyFor(courseId);
            return Path.Combine(StorageDirectory, fileName(courseKey, timestamp, Guid.NewGuid().ToString("N"), result));
        }
    }

    private static string fileName(string courseKey, long timestamp, string id, BmsCourseResult result) =>
        $"{courseKey}_{timestamp:D19}_{id}_{(int)result.Lamp}_{(result.Rank is { } rank ? (int)rank : "n")}_{result.Score?.TotalScore ?? 0}{file_extension}";

    private static string courseKeyFor(string courseId) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(courseId)));

    private static bool isValid(BmsCourseResult result) =>
        result.Version == current_version
        && result.Attempt != null;

    private static void writeAtomically(string path, BmsCourseResult result)
    {
        var temporary = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            File.WriteAllText(temporary, JsonSerializer.Serialize(result));
            File.Move(temporary, path, true);
        }
        finally
        {
            if (File.Exists(temporary))
                File.Delete(temporary);
        }
    }

    private sealed class CourseHistory
    {
        /// <summary>Result files in filename order. Null marks a file awaiting loading or a file without a valid result.</summary>
        internal readonly SortedDictionary<string, BmsCourseResult?> Results = new(StringComparer.Ordinal);

        /// <summary>Shared read and publication of persisted results. Null until the first read is requested.</summary>
        internal Task? Loading;
    }
}

internal readonly record struct BmsCourseResult(BmsLamp Lamp, ScoreRank? Rank, BmsCourseScoreData? Score, BmsCourseAttemptData? Attempt = null)
{
    public int Version { get; init; }

    [JsonIgnore]
    internal string? SourcePath { get; init; }
}

internal sealed record BmsCourseAttemptData
{
    public BmsCourseStatus Status { get; init; }

    public BmsGaugeType GaugeType { get; init; }

    public string[] ModAcronyms { get; init; } = [];

    public BmsCourseStageAttemptData[] Stages { get; init; } = [];

    internal static BmsCourseAttemptData From(BmsCourseSession session) => new()
    {
        Status = session.Status,
        GaugeType = session.GaugeType,
        ModAcronyms = session.Mods.Select(mod => mod.Acronym).ToArray(),
        Stages = session.Stages.Select(stage => new BmsCourseStageAttemptData
        {
            BeatmapHash = stage.Stage.Beatmap.Hash,
            Status = stage.Status,
            ScoreId = stage.Score?.ID,
        }).ToArray(),
    };
}

internal sealed record BmsCourseStageAttemptData
{
    public string BeatmapHash { get; init; } = string.Empty;

    public BmsCourseStageStatus Status { get; init; }

    public Guid? ScoreId { get; init; }
}

internal sealed record BmsCourseScoreData
{
    // System.Text.Json skips non-public accessors unless annotated, which would silently
    // round-trip persisted results with TotalScore = 0.
    [JsonInclude]
    public long TotalScore { get; private init; }

    internal static BmsCourseScoreData? From(ScoreInfo? score) => score == null
        ? null
        : new BmsCourseScoreData
        {
            TotalScore = score.TotalScore,
        };
}
