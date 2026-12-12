using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Linq;
using RhythmEngine.Core;
using osu.Game.Rulesets.Scoring;

namespace osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement.Profiles;

/// <summary>Maps engine identities to framework slots and decodes each stored slot exactly once.</summary>
internal sealed class HitResultMap
{
    /// <summary>Output slots, including aliases and events deliberately hidden with <see cref="HitResult.None"/>.</summary>
    private readonly FrozenDictionary<ResultId, HitResult> slots;

    /// <summary>Canonical result for each persisted slot. Aliases cannot be recovered from an aggregate count.</summary>
    internal FrozenDictionary<HitResult, ResultId> Stored { get; }

    internal HitResultMap((ResultId Id, HitResult Slot)[] stored, params (ResultId Id, HitResult Slot)[] outputOnly)
    {
        slots = stored.Concat(outputOnly).ToFrozenDictionary(pair => pair.Id, pair => pair.Slot);
        Stored = stored.ToFrozenDictionary(pair => pair.Slot, pair => pair.Id);
    }

    internal HitResult SlotFor(ResultId? result) => result == null ? HitResult.None
        : slots.TryGetValue(result, out var slot) ? slot : throw new ArgumentOutOfRangeException(nameof(result), result, null);

    internal IReadOnlyDictionary<ResultId, int> ReadCounts(IReadOnlyDictionary<HitResult, int> statistics)
    {
        var counts = new Dictionary<ResultId, int>(statistics.Count);
        foreach (var (slot, count) in statistics)
        {
            if (Stored.TryGetValue(slot, out var id))
                counts.Add(id, count);
        }

        return counts;
    }
}
