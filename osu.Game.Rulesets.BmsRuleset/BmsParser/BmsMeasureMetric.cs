using System;
using System.Collections.Generic;

namespace osu.Game.Rulesets.BmsRuleset.BmsParser;

/// <summary>Quarter-note distances on a chart timeline. A BMS coordinate counts measures and fractions
/// of measures; BMSON and converted beatmaps supply beat coordinates directly.</summary>
internal readonly struct BmsMeasureMetric
{
    /// <summary>Local beat lengths and pairwise subtree sums; null for a timeline already expressed in beats.</summary>
    private readonly double[]? lengths;

    /// <summary>First leaf of the range-sum tree. Leaves are indexed by zero-based measure number.</summary>
    private readonly int firstLeaf;

    internal BmsMeasureMetric(IReadOnlyList<BmsMeasureInfo> measures)
    {
        if (measures.Count == 0 || !measures[0].UsesMeasureCoordinates)
            return;

        firstLeaf = 1;
        while (firstLeaf < measures.Count)
            firstLeaf *= 2;
        lengths = new double[2 * firstLeaf];
        for (var i = 0; i < measures.Count; i++)
            lengths[firstLeaf + i] = measures[i].PlaybackBeats;
        for (var i = firstLeaf - 1; i > 0; i--)
            lengths[i] = lengths[2 * i] + lengths[2 * i + 1];
        if (!double.IsFinite(lengths[1]))
            throw new OverflowException("The BMS measure lengths exceed the finite chart coordinate range.");
    }

    internal double BeatsBetween(BmsPosition start, BmsPosition end)
    {
        if (lengths == null)
            return (end - start).ToDouble();

        var first = start.MeasureIndex;
        var last = end.MeasureIndex;
        if (first == last)
            return start == end ? 0 : start.LocalDistanceTo(end) * lengths[firstLeaf + first];

        // Only include the requested measures. Subtracting two absolute beat sums loses short
        // intervals after a very long bar or after many preceding fractional bars.
        var beats = start.FractionToEnd * lengths[firstLeaf + first];
        var lastFraction = end.FractionFromStart;
        if (lastFraction != 0)
            beats += lastFraction * lengths[firstLeaf + last];

        for (int left = firstLeaf + first + 1, right = firstLeaf + last; left < right; left /= 2, right /= 2)
        {
            if ((left & 1) != 0)
                beats += lengths[left++];
            if ((right & 1) != 0)
                beats += lengths[--right];
        }

        return beats;
    }
}
