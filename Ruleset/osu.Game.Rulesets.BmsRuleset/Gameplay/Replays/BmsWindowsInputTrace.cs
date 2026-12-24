#if DEV_CAPTURE_INPUT
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using JetBrains.Annotations;

namespace osu.Game.Rulesets.BmsRuleset.Gameplay.Replays;

internal sealed unsafe class BmsWindowsInputTrace
{
    private static readonly Guid win32_k_provider = new("8C416C79-D49B-4F01-A467-E56D3AA8234C");
    private const ulong input_keywords = 0xC00000;
    private const uint buffer_size_kilobytes = 64;
    private const uint buffer_count = 512;
    private const uint buffering_mode = 0x400;
    private const uint control_stop = 1;
    private const uint control_flush = 3;

    private readonly string name;
    private readonly long startedTicks;
    private long session;

    private BmsWindowsInputTrace(ulong session, string name)
    {
        this.session = (long)session;
        this.name = name;
        startedTicks = Stopwatch.GetTimestamp();
        AppDomain.CurrentDomain.ProcessExit += onProcessExit;
    }

    internal static BmsWindowsInputTrace? Start(Guid scoreId)
    {
        try
        {
            return start($"BmsInput-{scoreId:N}");
        }
        catch (Win32Exception exception)
        {
            BmsLogger.Log("Could not start the Win32k input trace.", exception: exception);
            return null;
        }
    }

    internal Capture SaveAndStop(string path)
    {
        var handle = (ulong)Interlocked.Exchange(ref session, 0);
        AppDomain.CurrentDomain.ProcessExit -= onProcessExit;
        var stoppedTicks = Stopwatch.GetTimestamp();
        if (handle == 0)
            return new Capture(startedTicks, stoppedTicks, false, null, null);

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var properties = control(handle, control_flush, name, path);
            return new Capture(startedTicks, stoppedTicks, true, properties.EventsLost, properties.LogBuffersLost);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or Win32Exception)
        {
            BmsLogger.Log($"Could not save the Win32k input trace at '{path}'.", exception: exception);
            return new Capture(startedTicks, stoppedTicks, false, null, null);
        }
        finally
        {
            stop(handle, name);
        }
    }

    private static EventTraceProperties control(ulong handle, uint operation, string name, string? path = null)
    {
        var nameOffset = sizeof(EventTraceProperties);
        var pathOffset = nameOffset + (name.Length + 1) * sizeof(char);
        var size = pathOffset + (path == null ? 0 : (path.Length + 1) * sizeof(char));
        Span<byte> buffer = size <= 1024 ? stackalloc byte[size] : new byte[size];
        buffer.Clear();

        fixed (byte* pointer = buffer)
        {
            var properties = (EventTraceProperties*)pointer;
            properties->Wnode.BufferSize = (uint)size;
            properties->LoggerNameOffset = (uint)nameOffset;
            if (path != null)
            {
                properties->LogFileNameOffset = (uint)pathOffset;
                path.AsSpan().CopyTo(new Span<char>(pointer + pathOffset, path.Length));
            }

            var error = controlTrace(handle, null, properties, operation);
            if (error != 0)
                throw new Win32Exception((int)error);

            return *properties;
        }
    }

    private static BmsWindowsInputTrace start(string name)
    {
        var size = sizeof(EventTraceProperties) + (name.Length + 1) * sizeof(char);
        var buffer = stackalloc byte[size];
        new Span<byte>(buffer, size).Clear();
        var properties = (EventTraceProperties*)buffer;
        properties->Wnode.BufferSize = (uint)size;
        properties->Wnode.ClientContext = 1; // QueryPerformanceCounter uses the same clock as Stopwatch.
        properties->Wnode.Flags = 0x20000; // WNODE_FLAG_TRACED_GUID
        properties->BufferSize = buffer_size_kilobytes;
        properties->MinimumBuffers = buffer_count;
        properties->MaximumBuffers = buffer_count;
        // Keep the circular ETW buffers in memory until the recording finishes.
        properties->LogFileMode = buffering_mode;
        properties->LoggerNameOffset = (uint)sizeof(EventTraceProperties);
        var error = startTrace(out var handle, name, properties);
        if (error != 0)
            throw new Win32Exception((int)error);

        // Restrict the session to device reads and messages entering or leaving an input queue.
        var eventIds = new EventIdFilter { FilterIn = 1, Count = 4 };
        eventIds.Events[0] = 63; // RetrieveInputMessage
        eventIds.Events[1] = 72; // InputDeviceRead start
        eventIds.Events[2] = 73; // InputDeviceRead stop
        eventIds.Events[3] = 88; // QueueInputMessage
        var filter = new EventFilterDescriptor { Ptr = (ulong)&eventIds, Size = (uint)sizeof(EventIdFilter), Type = 0x80000200 };
        var parameters = new EnableTraceParameters { Version = 2, EnableFilterDesc = &filter, FilterDescCount = 1 };
        error = enableTrace(handle, in win32_k_provider, 1, 4, input_keywords, 0, 2000, &parameters);
        if (error == 0)
            return new BmsWindowsInputTrace(handle, name);

        stop(handle, name);
        throw new Win32Exception((int)error);
    }

    private static void stop(ulong handle, string name)
    {
        try
        {
            control(handle, control_stop, name);
        }
        catch (Win32Exception exception)
        {
            BmsLogger.Log("Could not stop the Win32k input trace.", exception: exception);
        }
    }

    private void onProcessExit(object? sender, EventArgs e)
    {
        var handle = (ulong)Interlocked.Exchange(ref session, 0);
        if (handle != 0)
            stop(handle, name);
    }

    [UsedImplicitly(ImplicitUseTargetFlags.WithMembers)]
    internal sealed record Capture(long StartedTicks, long StoppedTicks, bool Saved, uint? EventsLost, uint? LogBuffersLost);

    [StructLayout(LayoutKind.Sequential)]
    private struct WnodeHeader
    {
        public uint BufferSize;
        public uint ProviderId;
        public ulong HistoricalContext;
        public long TimeStamp;
        public Guid Guid;
        public uint ClientContext;
        public uint Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct EventTraceProperties
    {
        public WnodeHeader Wnode;
        public uint BufferSize;
        public uint MinimumBuffers;
        public uint MaximumBuffers;
        public uint MaximumFileSize;
        public uint LogFileMode;
        public uint FlushTimer;
        public uint EnableFlags;
        public int AgeLimit;
        public uint NumberOfBuffers;
        public uint FreeBuffers;
        public uint EventsLost;
        public uint BuffersWritten;
        public uint LogBuffersLost;
        public uint RealTimeBuffersLost;
        public nint LoggerThreadId;
        public uint LogFileNameOffset;
        public uint LoggerNameOffset;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct EventIdFilter
    {
        public byte FilterIn;
        public byte Reserved;
        public ushort Count;
        public fixed ushort Events[4];
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct EventFilterDescriptor
    {
        public ulong Ptr;
        public uint Size;
        public uint Type;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct EnableTraceParameters
    {
        public uint Version;
        public uint EnableProperty;
        public uint ControlFlags;
        public Guid SourceId;
        public EventFilterDescriptor* EnableFilterDesc;
        public uint FilterDescCount;
    }

    [DllImport("advapi32.dll", EntryPoint = "StartTraceW", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern uint startTrace(out ulong sessionHandle, string sessionName, EventTraceProperties* properties);

    [DllImport("advapi32.dll", EntryPoint = "EnableTraceEx2", ExactSpelling = true)]
    private static extern uint enableTrace(ulong sessionHandle, in Guid providerId, uint controlCode, byte level,
                                           ulong matchAnyKeyword, ulong matchAllKeyword, uint timeout, EnableTraceParameters* parameters);

    [DllImport("advapi32.dll", EntryPoint = "ControlTraceW", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern uint controlTrace(ulong sessionHandle, string? sessionName, EventTraceProperties* properties, uint controlCode);
}
#endif
