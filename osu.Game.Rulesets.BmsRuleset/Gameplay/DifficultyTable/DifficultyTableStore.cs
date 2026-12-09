using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using osu.Game.Database;
using osu.Game.Beatmaps;
using osu.Game.Overlays.Notifications;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Configuration;
using osu.Game.Rulesets.BmsRuleset.Localisation;

namespace osu.Game.Rulesets.BmsRuleset.Gameplay.DifficultyTable;

/// <summary>
/// Result of an import operation.
/// </summary>
public record ImportResult(DifficultyTable Table);

public partial class DifficultyTableStore
{
    public IReadOnlyList<DifficultyTable> Tables => index.Tables;

    internal event Action? TablesChanged;

    internal CollectionSyncManager? CollectionSyncManager { get; }

    /// <summary>
    /// Optional; set after construction to enable automatic marker refresh when tables change.
    /// </summary>
    public DifficultyNameUpdater? DifficultyNameUpdater { get; set; }

    private static readonly HttpClient http_client = new();

    private readonly BmsRulesetConfigManager? config;
    private readonly string cacheDirectory;
    private readonly Lock indexLock = new();

    /// <summary>The ordered table list and its lookup data, published together after each change.</summary>
    private volatile TableIndex index = new([]);

    public DifficultyTableStore(
        BmsRulesetConfigManager? config, string cacheDirectory,
        CollectionSyncManager? syncManager = null,
        RealmAccess? realm = null)
    {
        this.config = config;
        this.cacheDirectory = cacheDirectory;
        CollectionSyncManager = syncManager;
        Directory.CreateDirectory(cacheDirectory);
        RefreshDiffNameEvent += notification => Task.Factory.StartNew(() =>
        {
            DifficultyNameUpdater?.RefreshAllMarkers(notification);
        }, TaskCreationOptions.LongRunning);

        TableListRebuildEvent += tb => CollectionSyncManager?.SyncInTransaction(realm, tb);
    }

    /// <summary>
    /// Reload all persisted table sources from local files or cached remote files.
    /// </summary>
    public void LoadPersistedTables()
    {
        lock (indexLock)
        {
            var sources = config?.Get<string>(BmsRulesetSetting.DifficultyTableSources) ?? string.Empty;
            var tables = new List<DifficultyTable>();
            foreach (var source in sources.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var remote = source.StartsWith("http://", StringComparison.Ordinal) || source.StartsWith("https://", StringComparison.Ordinal);
                var path = remote ? cacheFileForUrl(source) : source;
                if (File.Exists(path) && loadFromCache(path, source) is { } table)
                    tables.Add(table);
            }

            index = new TableIndex(tables);
        }

        TablesChanged?.Invoke();
    }

    /// <summary>
    /// User-initiated import: download/read, parse, index, update markers + collections.
    /// </summary>
    public async Task<ImportResult?> ImportAsync(string source, ProgressNotification notification, DifficultyTable? tableToReplace = null)
    {
        if (string.IsNullOrWhiteSpace(source)) return null;

        notification.Progress = 0f;

        // ── Stage 1: Read + Parse ──
        string json;
        string effectiveSource;

        var isUrl = source.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                    || source.StartsWith("https://", StringComparison.OrdinalIgnoreCase);

        if (isUrl)
        {
            effectiveSource = source;
            var body = await http_client.GetStringAsync(source).ConfigureAwait(false);

            var trimmed = body.TrimStart();
            if (trimmed.Length > 0 && (trimmed[0] == '{' || trimmed[0] == '['))
            {
                json = body;
            }
            else
            {
                // HTML — look for bmstable meta tag
                var jsonUrl = resolveUrlFromHtml(body, source);
                if (jsonUrl == null)
                {
                    notification.CompletionText = BmsStrings.MissingBmstableMeta(source);
                    notification.State = ProgressNotificationState.Cancelled;
                    return null;
                }

                json = await http_client.GetStringAsync(jsonUrl).ConfigureAwait(false);
            }

            // Write to cache
            var cachePath = cacheFileForUrl(source);
            await File.WriteAllTextAsync(cachePath, json).ConfigureAwait(false);
        }
        else
        {
            if (!File.Exists(source))
            {
                notification.CompletionText = BmsStrings.FileDoesNotExist;
                notification.State = ProgressNotificationState.Cancelled;
                return null;
            }

            effectiveSource = source;
            json = await File.ReadAllTextAsync(source).ConfigureAwait(false);
        }

        notification.Progress = 0.5f;

        var parsed = BmsTableJsonParser.Parse(json);
        if (parsed == null)
        {
            notification.CompletionText = BmsStrings.FailedToParseTable(source);
            notification.State = ProgressNotificationState.Cancelled;
            return null;
        }

        // If header has a separate data_url but no embedded charts, fetch data.
        var charts = parsed.Charts;
        var headerDataUrl = parsed.Header?.DataUrl;
        if (charts == null && headerDataUrl != null && isUrl)
        {
            var dataUrl = headerDataUrl.StartsWith("http", StringComparison.Ordinal)
                ? headerDataUrl
                : new Uri(new Uri(effectiveSource), headerDataUrl).ToString();

            BmsLogger.Log($"Fetching chart data from {dataUrl}");
            var dataJson = await http_client.GetStringAsync(dataUrl).ConfigureAwait(false);

            // Cache data separately so startup can restore without re-downloading.
            var dataCachePath = cacheFileForUrl(dataUrl);
            await File.WriteAllTextAsync(dataCachePath, dataJson).ConfigureAwait(false);

            var dataParsed = BmsTableJsonParser.Parse(dataJson);
            charts = dataParsed?.Charts;
        }

        // ── Stage 2: Merge + Index ──
        var tableSource = isUrl ? TableSource.RemoteUrl : TableSource.LocalFile;
        var table = BmsTableJsonParser.Merge(effectiveSource, tableSource, parsed.Header, charts);

        if (table == null)
        {
            notification.CompletionText = BmsStrings.NoValidTableEntries(source);
            notification.State = ProgressNotificationState.Cancelled;
            return null;
        }

        if (tableToReplace == null)
            AddTable(table, notification);
        else
            ReplaceTable(tableToReplace, table, notification);
        notification.Progress = 1;
        return new ImportResult(table);
    }

    public void NotifyToRebuildTableList(DifficultyTable? tableRemoved)
    {
        TableListRebuildEvent?.Invoke(tableRemoved);
    }

    public void NotifyToRefreshAllDiffNames(ProgressNotification? notification = null)
    {
        RefreshDiffNameEvent?.Invoke(notification);
    }

    #region Persistence

    private void persistTableList()
    {
        if (config == null) return;

        lock (indexLock)
            config.SetValue(BmsRulesetSetting.DifficultyTableSources, string.Join(";", Tables.Select(table => table.SourcePath)));
    }

    #endregion

    /// <summary>
    /// Fires when a table is added or removed, so the table list in settings can rebuild.
    /// </summary>
    public event Action<DifficultyTable?>? TableListRebuildEvent;

    public event Action<ProgressNotification?>? RefreshDiffNameEvent;


    #region Public CRUD

    /// <summary>
    /// Add a newly-imported table. Fires events for UI updates and triggers marker refresh.
    /// </summary>
    public void AddTable(DifficultyTable table, ProgressNotification? notification = null)
    {
        lock (indexLock)
            index = new TableIndex([.. Tables, table]);
        TablesChanged?.Invoke();
        NotifyToRebuildTableList(null);
        NotifyToRefreshAllDiffNames(notification);
        persistTableList();
    }

    /// <summary>
    /// Restore a table at startup. UI, marker, and collection events are not fired because those values are already persisted.
    /// </summary>
    public void RestoreTable(DifficultyTable table)
    {
        lock (indexLock)
            index = new TableIndex([.. Tables, table]);
        TablesChanged?.Invoke();
    }

    /// <summary>
    /// Remove a table and trigger cleanup events, including marker refresh.
    /// </summary>
    public void RemoveTable(DifficultyTable table, ProgressNotification? notification = null)
    {
        lock (indexLock)
        {
            var tables = Tables.ToList();
            if (tables.Remove(table))
                index = new TableIndex(tables);
        }
        TablesChanged?.Invoke();
        NotifyToRebuildTableList(table);
        NotifyToRefreshAllDiffNames(notification);
        persistTableList();
    }

    /// <summary>
    /// Replace an existing table with updated data. Removes the old entries from the index,
    /// inserts the new table at the same position, and fires all events including marker refresh.
    /// </summary>
    public void ReplaceTable(DifficultyTable oldTable, DifficultyTable newTable, ProgressNotification? notification = null)
    {
        lock (indexLock)
        {
            var tables = Tables.ToList();
            var oldIndex = tables.IndexOf(oldTable);
            if (oldIndex < 0)
                return;

            tables[oldIndex] = newTable;
            index = new TableIndex(tables);
        }

        TablesChanged?.Invoke();
        NotifyToRebuildTableList(null);
        NotifyToRefreshAllDiffNames(notification);
        persistTableList();
    }

    public List<(DifficultyTable table, TableEntry entry)> GetMarkers(string md5Hash, string? sha256Hash = null)
        => index.GetMarkers(md5Hash, sha256Hash);

    internal TableEntry? FindEntry(string hash) => index.FindEntry(hash);

    internal Dictionary<Guid, string> GetMarkerNames(IEnumerable<BeatmapInfo> beatmaps)
    {
        var snapshot = index;
        return beatmaps.ToDictionary(beatmap => beatmap.ID,
            beatmap => DifficultyNameUpdater.FormatMarkers(snapshot.GetMarkers(beatmap.MD5Hash, beatmap.Hash)));
    }

    #endregion

    private sealed class TableIndex
    {
        /// <summary>Table membership in user-selected order for this publication.</summary>
        internal IReadOnlyList<DifficultyTable> Tables { get; }

        /// <summary>Entries indexed by MD5 and SHA in table and source order.</summary>
        private readonly Dictionary<string, List<(int TableOrder, DifficultyTable Table, TableEntry Entry)>> byHash =
            new(StringComparer.OrdinalIgnoreCase);

        internal TableIndex(List<DifficultyTable> tables)
        {
            Tables = tables.AsReadOnly();
            for (var tableOrder = 0; tableOrder < tables.Count; tableOrder++)
            {
                var table = tables[tableOrder];
                foreach (var entry in table.Entries)
                {
                    foreach (var hash in entry.Hashes)
                    {
                        if (!byHash.TryGetValue(hash, out var matches))
                            byHash[hash] = matches = [];
                        matches.Add((tableOrder, table, entry));
                    }
                }
            }
        }

        internal TableEntry? FindEntry(string hash) => byHash.TryGetValue(hash, out var matches) ? matches[0].Entry : null;

        internal List<(DifficultyTable table, TableEntry entry)> GetMarkers(string md5, string? sha256)
        {
            byHash.TryGetValue(md5, out var md5Matches);
            var shaMatches = sha256 == null ? null : byHash.GetValueOrDefault(sha256);
            IEnumerable<(int TableOrder, DifficultyTable Table, TableEntry Entry)>? matches = md5Matches ?? shaMatches;
            if (md5Matches != null && shaMatches != null && !ReferenceEquals(md5Matches, shaMatches))
            {
                // Within a table, MD5 matches precede SHA-only matches, as in the marker display.
                matches = md5Matches.Concat(shaMatches).DistinctBy(match => (match.Table, match.Entry)).OrderBy(match => match.TableOrder);
            }

            return matches == null ? [] : matches.Select(match => (match.Table, match.Entry)).ToList();
        }
    }

    #region Cache

    private string cacheFileForUrl(string url)
    {
        var hash = Convert.ToHexString(SHA256.HashData(
            Encoding.UTF8.GetBytes(url))).ToLowerInvariant();
        return Path.Combine(cacheDirectory, $"{hash}.json");
    }

    private DifficultyTable? loadFromCache(string cachePath, string sourcePath)
    {
        try
        {
            var json = File.ReadAllText(cachePath);
            var parsed = BmsTableJsonParser.Parse(json);
            if (parsed == null) return null;

            // If the cached header has a data_url, try to load cached data separately.
            var charts = parsed.Charts;
            if (charts == null && parsed.Header?.DataUrl != null)
            {
                var dataUrl = parsed.Header.DataUrl.StartsWith("http", StringComparison.Ordinal)
                    ? parsed.Header.DataUrl
                    : new Uri(new Uri(sourcePath), parsed.Header.DataUrl).ToString();

                var dataCachePath = cacheFileForUrl(dataUrl);
                if (File.Exists(dataCachePath))
                {
                    var dataJson = File.ReadAllText(dataCachePath);
                    var dataParsed = BmsTableJsonParser.Parse(dataJson);
                    charts = dataParsed?.Charts;
                }
            }

            var source = sourcePath.StartsWith("http", StringComparison.Ordinal)
                ? TableSource.RemoteUrl
                : TableSource.LocalFile;

            return BmsTableJsonParser.Merge(sourcePath, source, parsed.Header, charts);
        }
        catch (Exception e)
        {
            BmsLogger.Error(e, $"Failed to read cached difficulty table {cachePath}: {e.Message}");
            return null;
        }
    }

    #endregion

    #region HTML parsing (unchanged)

    private static string? resolveUrlFromHtml(string html, string pageUrl)
    {
        var content = extractMetaContent(html, "bmstable")
                      ?? extractMetaContent(html, "bmstable-alt");

        if (string.IsNullOrWhiteSpace(content)) return null;

        if (content.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
            content.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            return content;

        return new Uri(new Uri(pageUrl), content).ToString();
    }

    private static string? extractMetaContent(string html, string name)
    {
        var pattern = $"<meta name=\"{name}\" content=\"";
        var start = html.IndexOf(pattern, StringComparison.OrdinalIgnoreCase);
        if (start < 0) return null;

        start += pattern.Length;
        var end = html.IndexOf('"', start);
        return end < 0 ? null : html[start..end];
    }

    #endregion

}
