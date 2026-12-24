using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace osu.Game.Rulesets.BmsRuleset.BmsParser;

internal static partial class BmsChartParser
{
    private static void sortHitObjects<T>(List<T> objects, bool tapsOnly, IComparer<T> comparer, Func<T, int> measureOf)
    {
        // Native rows are usually grouped by measure. Pure taps have unique sort keys,
        // so sorting each measure separately also preserves the order of coincident times.
        if (tapsOnly)
        {
            var items = CollectionsMarshal.AsSpan(objects);
            Comparison<T> compare = comparer.Compare;
            var first = 0;
            while (first < items.Length)
            {
                var measure = measureOf(items[first]);
                var end = first + 1;
                while (end < items.Length && measureOf(items[end]) == measure)
                    end++;

                items[first..end].Sort(compare);
                if (first > 0 && compare(items[first - 1], items[first]) > 0)
                    break;

                first = end;
            }

            if (first == items.Length)
                return;
        }

        objects.Sort(comparer);
    }

    private static List<RawCell> sortCells(List<RawCell> cells)
    {
        for (var i = 1; i < cells.Count; i++)
        {
            if (compareCells(cells[i - 1], cells[i]) <= 0)
                continue;

            // An exact position occurs only once within a source row, so these keys are unique.
            cells.Sort(compareCells);
            break;
        }

        return cells;
    }

    private static int compareCells(RawCell a, RawCell b)
    {
        var comparison = a.Position.CompareTo(b.Position);
        return comparison != 0 ? comparison : a.Sequence.CompareTo(b.Sequence);
    }
}
