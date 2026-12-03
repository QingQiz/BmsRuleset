using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using HarmonyLib;
using osu.Framework.Platform;
using osu.Game.Overlays;
using osu.Game.Overlays.Notifications;
using osu.Game.Rulesets.BmsRuleset.Localisation;

namespace osu.Game.Rulesets.BmsRuleset.IO;

internal static class BmsStorage
{
    internal const string ROOT_DIRECTORY = "bms";
    internal const string COURSE_RESULTS_DIRECTORY = "course-results";
    internal const string DIFFICULTY_TABLES_DIRECTORY = "difficulty-tables";
    internal const string SONG_SELECT_DIFFICULTY_FILE = "song-select-difficulty.bin";

    private const string native_directory = "ffmpeg";
    private const string logs_directory = "logs";
    private const string version_filename = "storage-version";
    private static readonly PropertyInfo? game_storage = AccessTools.DeclaredProperty(typeof(OsuGameBase), "Storage");
    private static readonly FieldInfo? notification_overlay = AccessTools.DeclaredField(typeof(OsuGame), "Notifications");
    private static volatile Storage? gameStorage;

    internal static string? NativeDirectory => gameStorage is { } storage
        ? GetFullPath(storage, native_directory)
        : null;

    internal static string TemporaryNativeDirectory => Path.Combine(Path.GetTempPath(), ROOT_DIRECTORY, native_directory);

    internal static string GetFullPath(Storage storage, string path) => storage.GetFullPath(Path.Combine(ROOT_DIRECTORY, path));

    internal static void InstallStartupMigration()
    {
        try
        {
            new Harmony("osu.Game.Rulesets.BmsRuleset.Storage").Patch(
                AccessTools.DeclaredMethod(typeof(OsuGameBase), "LoadComplete"),
                prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(BmsStorage), nameof(migrateOnStartup))));
        }
        catch (Exception exception)
        {
            BmsLogger.Log("Could not install BMS startup migration.", exception: exception);
        }
    }

    // Rulesets are registered during game load, before LoadComplete and before the first screen reads BMS files.
    // ReSharper disable once InconsistentNaming
    private static void migrateOnStartup(OsuGameBase __instance)
    {
        if (game_storage?.GetValue(__instance) is not Storage storage)
        {
            BmsLogger.Log("Could not access osu! storage for BMS migration.");
            return;
        }

        var startupLog = BmsLogger.UseStorage(storage, Path.Combine(ROOT_DIRECTORY, logs_directory));
        finishLogStartup(storage, startupLog);
        var migrated = Migrate(storage, Path.Combine(Path.GetTempPath(), "bms-ffmpeg"));
        gameStorage = storage;

        if (migrated && __instance is OsuGame game && notification_overlay?.GetValue(game) is INotificationOverlay notifications)
            notifications.Post(new SimpleNotification { Text = BmsStrings.StorageMigrated, IsImportant = false });
    }

    internal static bool Migrate(Storage storage, string legacyNativeDirectory)
    {
        var movedFiles = false;
        // Keep existing steps in order so older installations can upgrade and interrupted steps can resume.
        Action[] migrations = [() => migrateToVersion1(storage, legacyNativeDirectory, move)];
        var versionFile = GetFullPath(storage, version_filename);
        try
        {
            if (readVersion(versionFile) >= migrations.Length)
                return false;

            var root = Path.GetDirectoryName(versionFile)!;
            var mutexPath = OperatingSystem.IsWindows() ? root.ToUpperInvariant() : root;
            var mutexName = "osu.BmsRuleset.Storage." + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(mutexPath)));
            using var mutex = new Mutex(false, mutexName);
            try
            {
                mutex.WaitOne();
            }
            catch (AbandonedMutexException)
            {
                // A previous process stopped mid-migration. The version file records its last completed step.
            }

            try
            {
                Directory.CreateDirectory(root);
                for (var version = readVersion(versionFile); version < migrations.Length; version++)
                {
                    migrations[version]();
                    File.WriteAllText(versionFile + ".tmp", (version + 1).ToString(CultureInfo.InvariantCulture));
                    File.Move(versionFile + ".tmp", versionFile, overwrite: true);
                }
            }
            finally
            {
                mutex.ReleaseMutex();
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            BmsLogger.Log($"Could not complete BMS storage migration for '{versionFile}'.", exception: exception);
        }

        return movedFiles;

        void move(string source, string destination) => movedFiles |= moveFile(storage, source, destination);
    }

    private static int readVersion(string path)
    {
        try
        {
            var value = File.ReadAllText(path);
            if (int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var version))
                return version;

            throw new InvalidDataException($"Invalid BMS storage version in '{path}'.");
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            return 0;
        }
    }

    private static void migrateToVersion1(Storage storage, string legacyNativeDirectory, Action<string, string> move)
    {
        // Keep the version 1 paths fixed even if a later migration changes where the plugin reads or writes.
        moveFiles(storage.GetFullPath("difficulty-tables"), "difficulty-tables", "*.json",
            file => isHex(Path.GetFileNameWithoutExtension(file), 64), removeEmptyDirectory: true);
        moveFiles(storage.GetFullPath("bms-course-results"), "course-results", "*", removeEmptyDirectory: true);
        move(storage.GetFullPath("bms-song-select-difficulty.bin"), "song-select-difficulty.bin");
        move(storage.GetFullPath("bms-song-select-difficulty.bin.tmp"), "song-select-difficulty.bin.tmp");
        moveFiles(storage.GetFullPath("logs"), "logs", "*.bms.log",
            file => long.TryParse(Path.GetFileName(file).AsSpan()[..^".bms.log".Length], out _));
        moveFiles(legacyNativeDirectory, "ffmpeg", "bms-ffmpeg.*", isNativeCacheFile, removeEmptyDirectory: true);

        void moveFiles(string source, string destination, string pattern, Func<string, bool>? matches = null, bool removeEmptyDirectory = false)
        {
            string[] files;
            try
            {
                files = Directory.GetFiles(source, pattern);
            }
            catch (DirectoryNotFoundException)
            {
                return;
            }

            foreach (var file in files)
            {
                if (matches == null || matches(file))
                    move(file, Path.Combine(destination, Path.GetFileName(file)));
            }

            if (removeEmptyDirectory && !Directory.EnumerateFileSystemEntries(source).Any())
                Directory.Delete(source);
        }
    }

    private static bool moveFile(Storage storage, string source, string destination)
    {
        try
        {
            File.GetAttributes(source);
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            return false;
        }

        var target = GetFullPath(storage, destination);
        // A previous run may already have written newer data at the destination.
        if (File.Exists(target))
            target = GetFullPath(storage, Path.Combine("legacy", Guid.NewGuid().ToString("N"), destination));

        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        File.Move(source, target);
        return true;
    }

    private static bool isNativeCacheFile(string file)
    {
        var name = Path.GetFileNameWithoutExtension(file);
        return Path.GetExtension(file) is ".dll" or ".so" or ".dylib"
               && name.StartsWith("bms-ffmpeg.", StringComparison.Ordinal)
               && isHex(name["bms-ffmpeg.".Length..], 16);
    }

    private static bool isHex(string value, int length) => value.Length == length && value.All(Uri.IsHexDigit);

    private static void finishLogStartup(Storage storage, string? startupLog)
    {
        var directory = new DirectoryInfo(GetFullPath(storage, logs_directory));
        try
        {
            // Ruleset registration can emit diagnostics before the config supplies the game storage.
            if (startupLog != null)
                moveFile(storage, startupLog, Path.Combine(logs_directory, Path.GetFileName(startupLog)));

            if (!directory.Exists)
                return;

            // The framework only rotates files in its own log directory.
            var cutoff = DateTime.UtcNow.AddDays(-7);
            foreach (var file in directory.EnumerateFiles("*.bms.log"))
            {
                if (file.CreationTimeUtc < cutoff)
                    file.Delete();
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            BmsLogger.Log($"Could not complete BMS log setup for '{directory.FullName}'.", exception: exception);
        }
    }
}
