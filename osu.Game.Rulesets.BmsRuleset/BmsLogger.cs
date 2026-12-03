using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using HarmonyLib;
using osu.Framework.Logging;
using osu.Framework.Platform;
using osu.Game.IO;

namespace osu.Game.Rulesets.BmsRuleset;

/// <summary>
/// Central logger for the BMS ruleset. A named logger keeps ruleset diagnostics
/// out of osu!'s general runtime log while preserving the framework's filtering
/// and listener behaviour.
/// </summary>
internal static class BmsLogger
{
    private static readonly Logger logger = Logger.GetLogger("bms");
    private static readonly ConditionalWeakTable<Storage, Storage> log_storages = new();
    private static readonly bool can_redirect;

    static BmsLogger()
    {
        try
        {
            new Harmony("osu.Game.Rulesets.BmsRuleset.Logging").Patch(
                AccessTools.DeclaredMethod(typeof(Logger), "writePendingLines"),
                transpiler: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(BmsLogger), nameof(redirectLogStream))));
            can_redirect = true;
        }
        catch (Exception exception)
        {
            logger.Add("Failed to redirect BMS log files.", LogLevel.Verbose, exception);
        }
    }

    internal static string? UseStorage(Storage gameStorage, string directory)
    {
        if (!can_redirect || Logger.Storage is not { } frameworkStorage)
            return null;

        Logger.Flush();
        log_storages.AddOrUpdate(frameworkStorage, new WrappedStorage(gameStorage, directory));
        return frameworkStorage.GetFullPath(logger.Filename);
    }

    public static void Log(string message, LogLevel level = LogLevel.Verbose, Exception? exception = null)
        => logger.Add(message, level, exception);

    public static void Error(Exception exception, string message)
        => logger.Add(message, LogLevel.Error, exception);

    public static bool OpenLog()
    {
        // Diagnostics are queued asynchronously, so finish writing before opening the file.
        Logger.Flush();
        return getLogStorage(Logger.Storage, logger.Filename)?.OpenFileExternally(logger.Filename) == true;
    }

    public static void LogAudioFailure(string message, Exception? exception = null)
    {
        // Audio resources are optional and recoverable, so keep failures below osu!'s notification threshold.
        Log(message, LogLevel.Verbose, exception);
    }

    private static IEnumerable<CodeInstruction> redirectLogStream(IEnumerable<CodeInstruction> instructions)
    {
        var getStream = AccessTools.DeclaredMethod(typeof(Storage), nameof(Storage.GetStream));
        var replacement = AccessTools.DeclaredMethod(typeof(BmsLogger), nameof(openLogStream));
        var replacements = 0;

        // Keep framework log filtering, listeners and asynchronous writes for BMS diagnostics.
        foreach (var instruction in instructions)
        {
            if (instruction.Calls(getStream))
            {
                instruction.opcode = OpCodes.Call;
                instruction.operand = replacement;
                replacements++;
            }

            yield return instruction;
        }

        if (replacements != 1)
            throw new InvalidOperationException($"Expected one framework log file open, found {replacements}.");
    }

    private static Stream? openLogStream(Storage storage, string filename, FileAccess access, FileMode mode) =>
        getLogStorage(storage, filename)?.GetStream(filename, access, mode);

    private static Storage? getLogStorage(Storage? storage, string filename) =>
        storage != null && filename == logger.Filename && log_storages.TryGetValue(storage, out var redirected) ? redirected : storage;
}
