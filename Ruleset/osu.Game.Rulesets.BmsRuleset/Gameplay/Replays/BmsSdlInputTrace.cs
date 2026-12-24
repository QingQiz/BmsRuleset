#if DEV_CAPTURE_INPUT
using System;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using HarmonyLib;
using JetBrains.Annotations;
using osu.Framework.Platform;
using osu.Game.Rulesets.BmsRuleset.IO;
using osu.Game.Screens.Play;
using SDL;

namespace osu.Game.Rulesets.BmsRuleset.Gameplay.Replays;

internal sealed class BmsSdlInputTrace
{
    private const string diagnostics_directory = "diagnostics";
    private const int event_capacity = 65536;
    private static readonly Type? sdl_window_type = typeof(GameHost).Assembly.GetType("osu.Framework.Platform.SDL3.SDL3Window");
    private static readonly Lazy<bool> installed = new(install);
    private static BmsSdlInputTrace? active;

    private readonly IWindow window;
    private readonly IGameplayClock clock;
    private readonly Storage storage;
    private readonly Guid scoreId;
    private readonly string? sdlRevision;
    private readonly EventBuffer<KeyboardEvent> keyboardEvents = new();
    private readonly EventBuffer<ReplayEvent> replayFrames = new();
    private long startedTicks;
    private Task<BmsWindowsInputTrace?>? windowsTrace;

    private BmsSdlInputTrace(IWindow window, IGameplayClock clock, Storage storage, Guid scoreId)
    {
        this.window = window;
        this.clock = clock;
        this.storage = storage;
        this.scoreId = scoreId;
        sdlRevision = SDL3.SDL_GetRevision();
    }

    internal static BmsSdlInputTrace? TryCreate(IWindow window, IGameplayClock clock, Storage storage, Guid scoreId)
        => sdl_window_type?.IsInstanceOfType(window) == true && installed.Value
            ? new BmsSdlInputTrace(window, clock, storage, scoreId)
            : null;

    internal void Start()
    {
        startedTicks = Stopwatch.GetTimestamp();
        if (OperatingSystem.IsWindows())
            windowsTrace = Task.Run(() => BmsWindowsInputTrace.Start(scoreId));

        Volatile.Write(ref active, this);
    }

    internal void RecordReplayFrame(BmsReplayFrame frame)
    {
        if (startedTicks != 0)
            replayFrames.Append(new ReplayEvent(Stopwatch.GetTimestamp(), frame.Time));
    }

    internal void Finish()
    {
        if (startedTicks == 0)
            return;

        Interlocked.CompareExchange(ref active, null, this);
        var keys = keyboardEvents.Snapshot();
        var frames = replayFrames.Snapshot();
        var stoppedTicks = Stopwatch.GetTimestamp();
        _ = Task.Run(() => writeTraceAsync(stoppedTicks, keys, frames));
    }

    private async Task writeTraceAsync(long stoppedTicks, EventSnapshot<KeyboardEvent> keys, EventSnapshot<ReplayEvent> frames)
    {
        var filename = scoreId.ToString("N");
        var path = Path.Combine(BmsStorage.ROOT_DIRECTORY, diagnostics_directory, filename + ".sdl-input.json");

        try
        {
            var windows = windowsTrace == null ? null : await windowsTrace.ConfigureAwait(false);
            var etlPath = BmsStorage.GetFullPath(storage, Path.Combine(diagnostics_directory, filename + ".win32k.etl"));
            var trace = new Trace(scoreId, sdlRevision, Stopwatch.Frequency, startedTicks, stoppedTicks, windows?.SaveAndStop(etlPath),
                keys.Events, keys.Dropped, frames.Events, frames.Dropped);

            using var file = storage.CreateFileSafely(path);
            await JsonSerializer.SerializeAsync(file, trace).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            BmsLogger.Log($"Could not save the SDL input trace to '{path}'.", exception: exception);
        }
    }

    private static bool install()
    {
        try
        {
            const string filter_name = "HandleEventFromFilter";
            var method = AccessTools.DeclaredMethod(sdl_window_type, filter_name, [typeof(SDL_Event)])
                         ?? throw new MissingMethodException(sdl_window_type?.FullName, filter_name);
            new Harmony("osu.Game.Rulesets.BmsRuleset.SdlInputTrace").Patch(method,
                prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(BmsSdlInputTrace), nameof(beginKeyboardEvent))),
                postfix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(BmsSdlInputTrace), nameof(endKeyboardEvent))));
            return true;
        }
        catch (Exception exception)
        {
            BmsLogger.Log("Could not attach the BMS SDL input trace.", exception: exception);
            return false;
        }
    }

    // ReSharper disable InconsistentNaming
    private static void beginKeyboardEvent(object __instance, in SDL_Event __0, out (BmsSdlInputTrace Target, long Ticks)? __state)
    {
        __state = null;
        if (__0.Type is not (SDL_EventType.SDL_EVENT_KEY_DOWN or SDL_EventType.SDL_EVENT_KEY_UP))
            return;

        var target = Volatile.Read(ref active);
        if (target != null && ReferenceEquals(__instance, target.window)
                           && !target.clock.IsPaused.Value && target.window.IsActive.Value)
            __state = (target, Stopwatch.GetTimestamp());
    }

    private static void endKeyboardEvent(in SDL_Event __0, bool __result, (BmsSdlInputTrace Target, long Ticks)? __state)
    {
        // The filter handles gameplay keys immediately and leaves text input in the SDL queue.
        if (__result || __state is not { } capture)
            return;

        var (target, arrivalTicks) = capture;
        var key = __0.key;
        target.keyboardEvents.Append(new KeyboardEvent(key.timestamp, arrivalTicks, (uint)key.which, key.scancode, key.raw, key.down, key.repeat));
    }
    // ReSharper restore InconsistentNaming

    // SDL serializes filter callbacks. The recorder owns the other buffer on the update thread.
    // Publishing the count after the copy lets the snapshot read the committed prefix even if a callback is in flight.
    private sealed class EventBuffer<T> where T : struct
    {
        private readonly T[] events = new T[event_capacity];
        private int count;

        internal void Append(T value)
        {
            var index = count;
            if (index < events.Length)
                events[index] = value;

            Volatile.Write(ref count, index + 1);
        }

        internal EventSnapshot<T> Snapshot()
        {
            var recorded = Volatile.Read(ref count);
            var retained = Math.Min(recorded, events.Length);
            return new EventSnapshot<T>(events.AsMemory(0, retained), recorded - retained);
        }
    }

    private readonly record struct EventSnapshot<T>(ReadOnlyMemory<T> Events, int Dropped);

    [UsedImplicitly(ImplicitUseTargetFlags.WithMembers)]
    private sealed record Trace(
        Guid ScoreId,
        string? SdlRevision,
        long StopwatchFrequency,
        long StartedTicks,
        long StoppedTicks,
        BmsWindowsInputTrace.Capture? WindowsTrace,
        ReadOnlyMemory<KeyboardEvent> KeyboardEvents,
        int DroppedKeyboardEvents,
        ReadOnlyMemory<ReplayEvent> ReplayFrames,
        int DroppedReplayFrames)
    {
        public int ProcessId { get; } = Environment.ProcessId;
    }

    [UsedImplicitly(ImplicitUseTargetFlags.WithMembers)]
    private readonly record struct KeyboardEvent(
        ulong SdlTimestampNanoseconds,
        long ArrivalTicks,
        uint KeyboardId,
        SDL_Scancode Scancode,
        ushort RawCode,
        bool Down,
        bool Repeat);

    [UsedImplicitly(ImplicitUseTargetFlags.WithMembers)]
    private readonly record struct ReplayEvent(long RecordTicks, double GameplayMilliseconds);
}
#endif
