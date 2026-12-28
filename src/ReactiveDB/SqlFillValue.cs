// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Numerics;

namespace ReactiveDB;

/// <summary>Interpolates a missing sample without narrowing wide values or temporal units.</summary>
/// <param name="X">Position of the missing sample.</param>
/// <param name="Left">Lower coordinate.</param>
/// <param name="Right">Upper coordinate.</param>
internal readonly record struct SqlFillValue(decimal X, decimal Left, decimal Right)
{
    /// <summary>Computes the result in the anchor domain.</summary>
    /// <param name="a">Lower sample.</param>
    /// <param name="b">Upper sample.</param>
    /// <returns>Interpolated sample, or null outside the destination range.</returns>
    internal object? Interpolate(object a, object b)
    {
        try
        {
            return a switch
            {
                DateOnly date => DateOnly.FromDayNumber(checked((int)Ticks(date.DayNumber, ((DateOnly)b).DayNumber))),
                DateTime stamp => new DateTime(Ticks(stamp.Ticks, ((DateTime)b).Ticks), stamp.Kind),
                DateTimeOffset instant => Instant(instant, (DateTimeOffset)b),
                TimeOnly time => new TimeOnly(Ticks(time.Ticks, ((TimeOnly)b).Ticks)),
                TimeSpan duration => TimeSpan.FromTicks(Ticks(duration.Ticks, ((TimeSpan)b).Ticks)),
                TimeWithOffset clock => SqlFillOffset.Interpolate(clock, (TimeWithOffset)b, X, Left, Right),
                Interval interval => SqlFillInterval.Interpolate(interval, (Interval)b, X, Left, Right),
                NanosecondTimestamp nano => Nano(nano, (NanosecondTimestamp)b),
                _ => Number(a, b),
            };
        }
        catch (OverflowException)
        {
            return null;
        }
        catch (ArgumentOutOfRangeException)
        {
            return null;
        }
    }

    /// <summary>Interpolates UTC ticks before restoring the anchor offset.</summary>
    /// <param name="a">Lower instant.</param>
    /// <param name="b">Upper instant.</param>
    /// <returns>Instant in the original offset.</returns>
    private DateTimeOffset Instant(DateTimeOffset a, DateTimeOffset b) =>
        new(checked(Ticks(a.UtcTicks, b.UtcTicks) + a.Offset.Ticks), a.Offset);

    /// <summary>Retains sub-tick timestamps.</summary>
    /// <param name="a">Lower timestamp.</param>
    /// <param name="b">Upper timestamp.</param>
    /// <returns>Timestamp in the source clock.</returns>
    private NanosecondTimestamp Nano(NanosecondTimestamp a, NanosecondTimestamp b) =>
        new(Wide(a.NanosecondsSinceUnixEpoch, b.NanosecondsSinceUnixEpoch), a.IsAdjustedToUtc);

    /// <summary>Interpolates integral time units exactly.</summary>
    /// <param name="a">Lower time.</param>
    /// <param name="b">Upper time.</param>
    /// <returns>Time in source units.</returns>
    private long Ticks(long a, long b) => (long)SqlFillWide.Interpolate(a, b, X, Left, Right);

    /// <summary>Preserves integer and fixed-point precision.</summary>
    /// <param name="a">Lower value.</param>
    /// <param name="b">Upper value.</param>
    /// <returns>Typed numeric value.</returns>
    private object? Number(object a, object b) => a switch
    {
        _ when a is ExactDecimal || b is ExactDecimal => SqlFillExact.Interpolate(a, b, X, Left, Right),
        BigInteger integer => SqlFillWide.Interpolate(integer, SqlBigNumber.Integer(b), X, Left, Right),
        Int128 signed => Wide(signed, Int128.CreateChecked(SqlBigNumber.Integer(b))),
        UInt128 unsigned => Wide(unsigned, UInt128.CreateChecked(SqlBigNumber.Integer(b))),
        double => Floating<double>(a, b),
        float => Floating<float>(a, b),
        _ => Standard(a, b),
    };

    /// <summary>Rescales wide integers without an intermediate decimal cast.</summary>
    /// <typeparam name="T">Wide integer.</typeparam>
    /// <param name="a">Lower sample.</param>
    /// <param name="b">Upper sample.</param>
    /// <returns>Rounded integer.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private T Wide<T>(T a, T b)
        where T : IBinaryInteger<T> =>
        T.CreateChecked(SqlFillWide.Interpolate(BigInteger.CreateChecked(a), BigInteger.CreateChecked(b), X, Left, Right));

    /// <summary>Uses the original floating range and avoids overflowing differences between opposite signs.</summary>
    /// <typeparam name="T">Floating storage type.</typeparam>
    /// <param name="a">Lower sample.</param>
    /// <param name="b">Upper sample.</param>
    /// <returns>Finite result or null.</returns>
    private T? Floating<T>(object a, object b)
        where T : struct, IFloatingPointIeee754<T>
    {
        var first = SqlWideMath.ToDouble(a);
        var second = SqlWideMath.ToDouble(b);
        var result = double.Lerp(first, second, SqlRealNumber.FromDecimal((X - Left) / (Right - Left)));
        var narrowed = T.CreateTruncating(result);
        return T.IsFinite(narrowed) ? narrowed : null;
    }

    /// <summary>Interpolates ordinary numbers without boxing the intermediate decimal.</summary>
    /// <param name="a">Lower sample.</param>
    /// <param name="b">Upper sample.</param>
    /// <returns>Sample with its original storage type.</returns>
    private object Standard(object a, object b)
    {
        var first = Convert.ToDecimal(a, CultureInfo.InvariantCulture);
        var second = Convert.ToDecimal(b, CultureInfo.InvariantCulture);
        decimal result;
        try
        {
            result = first + ((second - first) * ((X - Left) / (Right - Left)));
        }
        catch (OverflowException)
        {
            result = SqlFillExact.Recover(first, second, X, Left, Right);
        }

        return a switch
        {
            int => Convert.ToInt32(result),
            long => Convert.ToInt64(result),
            decimal => result,
            _ => Convert.ChangeType(result, a.GetType(), CultureInfo.InvariantCulture),
        };
    }
}
