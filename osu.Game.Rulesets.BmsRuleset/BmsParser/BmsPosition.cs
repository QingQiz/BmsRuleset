using System;

namespace osu.Game.Rulesets.BmsRuleset.BmsParser;

/// <summary>A chart coordinate in measures for BMS rows or quarter-note beats for beat-based timelines.</summary>
public readonly record struct BmsPosition : IComparable<BmsPosition>
{
    /// <summary>Zero-based measure number or whole beats, rounded towards negative infinity.</summary>
    private readonly long whole;

    /// <summary>Reduced, nonnegative numerator within the measure or beat.</summary>
    private readonly long localNumerator;

    /// <summary>Reduced denominator for a nonzero offset. Zero encodes a whole position, including the default origin.</summary>
    private readonly long localDenominator;

    private BmsPosition(long whole, long numerator = 0, long denominator = 0)
    {
        this.whole = whole;
        localNumerator = numerator;
        localDenominator = denominator;
    }

    /// <summary>Positive denominator of the reduced fraction, including one for a whole position.</summary>
    private long denominator => localDenominator == 0 ? 1 : localDenominator;

    /// <summary>Signed improper numerator for scaling an interval.</summary>
    private Int128 numerator => (Int128)whole * denominator + localNumerator;

    /// <summary>Measure containing this coordinate on a BMS timeline.</summary>
    internal int MeasureIndex => checked((int)whole);

    /// <summary>Creates a BMS coordinate from a zero-based measure and cell. Its closing boundary is the next measure's opening.</summary>
    public static BmsPosition FromCell(int measure, int index = 0, int count = 1)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(measure);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(count);
        if ((uint)index > (uint)count)
            throw new ArgumentOutOfRangeException(nameof(index));

        if (index == 0)
            return new BmsPosition(measure);
        if (index == count)
            return new BmsPosition(checked(measure + 1));

        if (int.IsPow2(count))
        {
            var shift = int.TrailingZeroCount(index);
            return new BmsPosition(measure, index >> shift, count >> shift);
        }

        var divisor = count;
        var remainder = index;
        while (remainder != 0)
            (divisor, remainder) = (remainder, divisor % remainder);

        return new BmsPosition(measure, index / divisor, count / divisor);
    }

    /// <summary>Represents an integer source pulse before conversion into beat coordinates.</summary>
    public static BmsPosition FromPulse(long pulse) => new(pulse);

    /// <summary>Limits rounding to the import of a floating-point mania beat coordinate.</summary>
    internal static BmsPosition FromApproximateBeats(double beats)
    {
        // A shared binary denominator keeps segment boundaries and their differences representable
        // even after many BPM changes. Rounding the absolute position avoids per-segment accumulation.
        const long precision = 1L << 40;
        var whole = checked((long)Math.Floor(beats));
        var offset = (long)Math.Round((beats - whole) * precision);
        return fromParts(whole, offset, precision);
    }

    private static BmsPosition fromParts(Int128 whole, Int128 offset, Int128 bottom)
    {
        if (offset < 0 || offset >= bottom)
        {
            whole += offset / bottom;
            offset %= bottom;
            if (offset < 0)
            {
                whole--;
                offset += bottom;
            }
        }

        if (offset == 0)
            return new BmsPosition(checked((long)whole));

        var common = gcd(offset, bottom);
        return new BmsPosition(checked((long)whole), checked((long)(offset / common)), checked((long)(bottom / common)));
    }

    private static Int128 gcd(Int128 a, Int128 b)
    {
        while (b != 0)
            (a, b) = (b, a % b);

        return a;
    }

    public int CompareTo(BmsPosition other)
    {
        var order = whole.CompareTo(other.whole);
        if (order != 0)
            return order;

        return localDenominator == other.localDenominator
            ? localNumerator.CompareTo(other.localNumerator)
            : ((Int128)localNumerator * other.denominator).CompareTo((Int128)other.localNumerator * denominator);
    }

    public static bool operator <(BmsPosition left, BmsPosition right) => left.CompareTo(right) < 0;
    public static bool operator >(BmsPosition left, BmsPosition right) => left.CompareTo(right) > 0;
    public static bool operator <=(BmsPosition left, BmsPosition right) => left.CompareTo(right) <= 0;
    public static bool operator >=(BmsPosition left, BmsPosition right) => left.CompareTo(right) >= 0;

    public static BmsPosition operator +(BmsPosition a, BmsPosition b)
    {
        if (a.localNumerator == 0)
            return new BmsPosition(checked(a.whole + b.whole), b.localNumerator, b.localDenominator);
        if (b.localNumerator == 0)
            return new BmsPosition(checked(a.whole + b.whole), a.localNumerator, a.localDenominator);

        return fromParts((Int128)a.whole + b.whole, (Int128)a.localNumerator * b.denominator + (Int128)b.localNumerator * a.denominator,
                         (Int128)a.denominator * b.denominator);
    }

    public static BmsPosition operator -(BmsPosition a, BmsPosition b)
    {
        if (b.localNumerator == 0)
            return new BmsPosition(checked(a.whole - b.whole), a.localNumerator, a.localDenominator);

        return fromParts((Int128)a.whole - b.whole, (Int128)a.localNumerator * b.denominator - (Int128)b.localNumerator * a.denominator,
                         (Int128)a.denominator * b.denominator);
    }

    public static BmsPosition operator *(BmsPosition value, int factor) =>
        fromParts((Int128)value.whole * factor, (Int128)value.localNumerator * factor, value.denominator);

    public static BmsPosition operator /(BmsPosition value, int parts)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(parts);
        return fromParts(0, value.numerator, (Int128)value.denominator * parts);
    }

    /// <summary>Interpolates within a beat interval, reducing before adding the whole-beat offset.</summary>
    internal BmsPosition Portion(int index, int divisions) =>
        fromParts(0, checked(numerator * index), (Int128)denominator * divisions);

    internal int DenominatorUpTo(int limit) => (int)Math.Min(denominator, limit);

    /// <summary>Denominator of this positive offset as a fraction of the measure's beat length, capped for practice.</summary>
    internal int RelativeDenominatorUpTo(BmsPosition length, int limit)
    {
        // (a/b)/(c/d) has denominator (c/gcd(a,c)) * (b/gcd(b,d)) in lowest terms.
        // Limit each factor before multiplying: the practice grid only needs to know if it fits.
        var span = length.numerator;
        var first = span / gcd(numerator, span);
        if (first >= limit)
            return limit;
        var second = denominator / gcd(denominator, length.denominator);
        return (int)Int128.Min(limit, first * second);
    }

    // BMS row indices and grid cells are bounded by Int32. Subtract before projecting nearby cells.
    internal double LocalDistanceTo(BmsPosition end)
    {
        if (localDenominator == end.localDenominator)
            return (end.localNumerator - localNumerator) / (double)denominator;

        var distance = (Int128)end.localNumerator * denominator - (Int128)localNumerator * end.denominator;
        return (double)distance / (double)((Int128)denominator * end.denominator);
    }

    /// <summary>Fraction from the opening boundary to the current cell.</summary>
    internal double FractionFromStart => localNumerator / (double)denominator;

    /// <summary>Fraction from the current cell to the closing boundary.</summary>
    internal double FractionToEnd => (denominator - localNumerator) / (double)denominator;

    internal double ToDouble() => whole < 0 && localNumerator != 0
        ? (whole + 1) - FractionToEnd
        : whole + FractionFromStart;
}
