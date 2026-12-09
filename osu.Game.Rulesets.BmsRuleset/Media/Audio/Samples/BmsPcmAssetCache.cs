using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using osu.Game.Rulesets.BmsRuleset.Media.Audio.Processing;

namespace osu.Game.Rulesets.BmsRuleset.Media.Audio.Samples;

internal sealed class BmsPcmAssetCache : IDisposable
{
    private const long default_soft_budget = 512L * 1024 * 1024;
    private const int default_startup_frames = BmsFixedRatePcmProcessor.DEFAULT_CHUNK_FRAMES * 2;

    private readonly Func<string, CancellationToken, Task<BmsFixedRatePcmProcessor>> sourceFactory;
    private readonly SemaphoreSlim processingSlots;
    private readonly CancellationTokenSource disposalCancellation = new();
    /// <summary>Current assets by resource identity, owned under <see cref="lifecycleLock"/>.</summary>
    private readonly Dictionary<string, CacheEntry> entries = new();
    private readonly object lifecycleLock = new();

    /// <summary>Shared notification that an asset's final reference was released.</summary>
    private readonly Action onAssetUnused;

    private long residentPcmBytes;
    private int evictionRequested = 1;
    private bool disposed;

    internal BmsPcmAssetCache(
        Func<string, CancellationToken, Task<BmsFixedRatePcmProcessor>> sourceFactory)
    {
        ArgumentNullException.ThrowIfNull(sourceFactory);
        this.sourceFactory = sourceFactory;
        onAssetUnused = requestEviction;
        processingSlots = new SemaphoreSlim(2, 2);
    }

    internal BmsPcmAssetLease Acquire(string resourceIdentity)
    {
        ArgumentException.ThrowIfNullOrEmpty(resourceIdentity);

        lock (lifecycleLock)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (!entries.TryGetValue(resourceIdentity, out var entry))
            {
                entry = createEntry(resourceIdentity);
                entries.Add(resourceIdentity, entry);
            }

            entry.Asset.Retain();
            return new BmsPcmAssetLease(entry.Asset, entry.Ready, entry.Asset.Release);
        }
    }

    internal void EvictUnused()
    {
        if (Interlocked.Read(ref residentPcmBytes) <= default_soft_budget)
            return;

        // Pinned resources can exceed the soft budget for many frames. Retry only when
        // completion, release or renewed budget pressure can change the outcome.
        if (Interlocked.Exchange(ref evictionRequested, 0) == 0)
            return;

        lock (lifecycleLock)
        {
            if (disposed)
                return;

            // This lock excludes new leases, and mixer submissions retain PCM under an existing lease.
            var candidates = entries
                .Where(pair => !pair.Value.Asset.IsInUse && pair.Value.Asset.IsComplete)
                .OrderBy(pair => pair.Value.Asset.LastReleasedTimestamp)
                .ToArray();

            foreach (var candidate in candidates)
            {
                if (Interlocked.Read(ref residentPcmBytes) <= default_soft_budget)
                    break;

                entries.Remove(candidate.Key);

                var bytes = candidate.Value.Asset.ResidentBytes;
                candidate.Value.Asset.DisposePublishedChunks();
                Interlocked.Add(ref residentPcmBytes, -bytes);
            }
        }
    }

    public void Dispose()
    {
        CacheEntry[] processingEntries;

        lock (lifecycleLock)
        {
            if (disposed)
                return;

            disposed = true;
            processingEntries = entries.Values.ToArray();
            entries.Clear();
        }

        disposalCancellation.Cancel();

        try
        {
            Task.WhenAll(processingEntries.Select(entry => entry.Completion)).GetAwaiter().GetResult();
        }
        catch (OperationCanceledException)
        {
        }

        foreach (var entry in processingEntries)
            entry.Asset.DisposePublishedChunks();

        Interlocked.Exchange(ref residentPcmBytes, 0);
        processingSlots.Dispose();
        disposalCancellation.Dispose();
    }

    private CacheEntry createEntry(string resourceIdentity)
    {
        var asset = new BmsPcmAsset(BmsFixedRatePcmProcessor.OUTPUT_SAMPLE_RATE, BmsFixedRatePcmProcessor.OUTPUT_CHANNELS, onAssetUnused);
        var entry = new CacheEntry(asset);
        entry.Completion = Task.Run(() => processEntry(resourceIdentity, entry), CancellationToken.None);
        return entry;
    }

    private async Task processEntry(string resourceIdentity, CacheEntry entry)
    {
        var acquiredSlot = false;

        try
        {
            await processingSlots.WaitAsync(disposalCancellation.Token).ConfigureAwait(false);
            acquiredSlot = true;

            using var processor = await sourceFactory(resourceIdentity, disposalCancellation.Token).ConfigureAwait(false);
            entry.Asset.SetOriginalDuration(processor.OriginalDurationMilliseconds);

            foreach (var chunk in processor.ProcessChunks(disposalCancellation.Token))
            {
                entry.Asset.Publish(chunk);
                var bytes = (long)chunk.Samples.Length * sizeof(float);
                var resident = Interlocked.Add(ref residentPcmBytes, bytes);
                if (resident > default_soft_budget && resident - bytes <= default_soft_budget)
                    requestEviction();

                if (entry.Asset.PublishedFrameCount >= default_startup_frames)
                {
                    entry.MarkReady();
                    processingSlots.Release();
                    acquiredSlot = false;
                    await Task.Yield();
                    await processingSlots.WaitAsync(disposalCancellation.Token).ConfigureAwait(false);
                    acquiredSlot = true;
                }
            }

            entry.Asset.Complete(entry.Asset.PublishedFrameCount);
            requestEviction();
            entry.MarkReady();
        }
        catch (OperationCanceledException) when (disposalCancellation.IsCancellationRequested)
        {
            entry.Asset.Fail();
            entry.MarkUnavailable();
        }
        catch (Exception exception)
        {
            entry.Asset.Fail();
            entry.MarkUnavailable();
            BmsLogger.LogAudioFailure($"Failed to prepare BMS PCM resource '{resourceIdentity}'.", exception);
        }
        finally
        {
            if (acquiredSlot)
                processingSlots.Release();
        }
    }

    // The mixer can release the last reference from its audio callback.
    private void requestEviction() => Interlocked.Exchange(ref evictionRequested, 1);

    private sealed class CacheEntry(BmsPcmAsset asset)
    {
        private readonly TaskCompletionSource ready = new(TaskCreationOptions.RunContinuationsAsynchronously);

        internal BmsPcmAsset Asset { get; } = asset;

        internal Task Ready => ready.Task;

        internal Task Completion { get; set; } = Task.CompletedTask;

        internal void MarkReady()
        {
            Asset.MarkReady();
            ready.TrySetResult();
        }

        internal void MarkUnavailable() => ready.TrySetResult();
    }
}

internal sealed class BmsPcmAssetLease : IDisposable
{
    private Action? release;

    internal BmsPcmAsset Asset { get; }

    internal Task Ready { get; }

    internal BmsPcmAssetLease(BmsPcmAsset asset, Task ready, Action release)
    {
        Asset = asset;
        Ready = ready;
        this.release = release;
    }

    public void Dispose() => Interlocked.Exchange(ref release, null)?.Invoke();
}
