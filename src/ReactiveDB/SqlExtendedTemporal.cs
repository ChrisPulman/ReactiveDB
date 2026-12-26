// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB;

/// <summary>Exact SQL calendar and timestamp values outside the ordinary CLR representation.</summary>
/// <param name="Count">Signed count in the logical unit, or a reserved infinity marker.</param>
/// <param name="Unit">Logical calendar or timestamp unit.</param>
internal readonly record struct SqlExtendedTemporal(long Count, SqlTemporalUnit Unit)
{
    /// <summary>Nanoseconds in one second.</summary>
    internal const long NanosPerSecond = 1_000_000_000;

    /// <summary>Nanoseconds in one minute.</summary>
    internal const long NanosPerMinute = 60 * NanosPerSecond;

    /// <summary>Nanoseconds in one hour.</summary>
    internal const long NanosPerHour = 60 * NanosPerMinute;

    /// <summary>Nanoseconds in one civil day.</summary>
    internal const long NanosPerDay = 86_400 * NanosPerSecond;

    /// <summary>Nanoseconds in one microsecond.</summary>
    internal const int NanosPerMicrosecond = 1_000;

    /// <summary>Nanoseconds in one millisecond.</summary>
    internal const int NanosPerMillisecond = 1_000_000;

    /// <summary>Nanoseconds in one CLR tick.</summary>
    internal const int NanosPerTick = 100;

    /// <summary>CLR day number corresponding to the Unix epoch.</summary>
    internal const int UnixDayNumber = 719_162;

    /// <summary>Gets a value indicating whether this is an infinity marker.</summary>
    internal bool IsInfinite => Count is long.MinValue or long.MaxValue;

    /// <summary>Gets a value indicating whether this is an absolute instant.</summary>
    internal bool IsAware => Unit == SqlTemporalUnit.Instant;

    /// <summary>Gets the exact finite epoch count in nanoseconds.</summary>
    /// <exception cref="FormatException">Infinity cannot be expressed as a finite epoch count.</exception>
    internal Int128 Nanoseconds => IsInfinite
        ? throw new FormatException("An infinite temporal value has no finite epoch count.")
        : (Int128)Count * Factor(Unit);

    /// <inheritdoc/>
    public override string ToString()
    {
        if (IsInfinite)
        {
            return Count < 0 ? "-infinity" : "infinity";
        }

        var days = FloorDivide(Nanoseconds, NanosPerDay);
        var (year, month, day) = SqlGregorian.Fields((long)days);
        var text = string.Create(CultureInfo.InvariantCulture, $"{(year <= 0 ? 1 - year : year):D4}-{month:D2}-{day:D2}");
        if (Unit != SqlTemporalUnit.Date)
        {
            text = $"{text} {ClockText((long)(Nanoseconds - (days * NanosPerDay)))}";
            if (IsAware)
            {
                text += "+00:00";
            }
        }

        return year <= 0 ? $"{text} BC" : text;
    }

    /// <summary>Finds the nanoseconds per unit.</summary>
    /// <param name="unit">Logical unit.</param>
    /// <returns>Unit width.</returns>
    internal static long Factor(SqlTemporalUnit unit) => unit switch
    {
        SqlTemporalUnit.Date => NanosPerDay,
        SqlTemporalUnit.Second => NanosPerSecond,
        SqlTemporalUnit.Millisecond => NanosPerMillisecond,
        SqlTemporalUnit.Nanosecond => 1,
        _ => NanosPerMicrosecond,
    };

    /// <summary>Divides toward negative infinity to locate a containing unit.</summary>
    /// <param name="value">Signed count.</param>
    /// <param name="divisor">Positive unit width.</param>
    /// <returns>Floor quotient.</returns>
    internal static Int128 FloorDivide(Int128 value, long divisor) =>
        (value / divisor) - (value % divisor < 0 ? 1 : 0);

    /// <summary>Constructs a finite SQL date.</summary>
    /// <param name="days">Days since the epoch.</param>
    /// <returns>CLR or extended date.</returns>
    /// <exception cref="OverflowException">The day count is outside the finite DATE range.</exception>
    internal static object Date(long days)
    {
        if (days is <= int.MinValue or >= int.MaxValue)
        {
            throw new OverflowException("DATE day count is outside its finite range.");
        }

        var calendarDay = days + UnixDayNumber;
        return calendarDay >= 0 && calendarDay <= DateOnly.MaxValue.DayNumber
            ? DateOnly.FromDayNumber((int)calendarDay)
            : new SqlExtendedTemporal(days, SqlTemporalUnit.Date);
    }

    /// <summary>Converts exact epoch nanoseconds to the target unit.</summary>
    /// <param name="nanoseconds">Signed epoch nanoseconds.</param>
    /// <param name="unit">Logical result unit.</param>
    /// <returns>Finite scalar.</returns>
    internal static object Finite(Int128 nanoseconds, SqlTemporalUnit unit)
    {
        var count = checked((long)FloorDivide(nanoseconds, Factor(unit)));
        return unit == SqlTemporalUnit.Date ? Date(count) : FromCount(count, unit);
    }

    /// <summary>Constructs a timestamp without accepting reserved counts as finite values.</summary>
    /// <param name="count">Finite count in the logical unit.</param>
    /// <param name="unit">Logical result unit.</param>
    /// <returns>CLR or extended timestamp.</returns>
    /// <exception cref="OverflowException">The epoch count is a reserved infinity marker.</exception>
    internal static object FromCount(long count, SqlTemporalUnit unit)
    {
        if (count is long.MinValue or long.MaxValue)
        {
            throw new OverflowException("Timestamp count is outside its finite range.");
        }

        if (unit is SqlTemporalUnit.Microsecond or SqlTemporalUnit.Instant)
        {
            var ticks = ((Int128)count * TimeSpan.TicksPerMicrosecond) + DateTime.UnixEpoch.Ticks;
            if (ticks >= DateTime.MinValue.Ticks && ticks <= DateTime.MaxValue.Ticks)
            {
                return unit == SqlTemporalUnit.Instant
                    ? new DateTimeOffset((long)ticks, TimeSpan.Zero)
                    : (object)new DateTime((long)ticks, DateTimeKind.Unspecified);
            }
        }

        return new SqlExtendedTemporal(count, unit);
    }

    /// <summary>Recognizes calendar dates and timestamps.</summary>
    /// <param name="value">SQL value.</param>
    /// <returns>Whether the value is a date or timestamp.</returns>
    internal static bool IsCalendar(object? value) => value is DateOnly or DateTime or DateTimeOffset or SqlExtendedTemporal or NanosecondTimestamp;

    /// <summary>Identifies absolute instants independently of CLR DateTime.Kind.</summary>
    /// <param name="value">Temporal value.</param>
    /// <returns>Whether the value denotes an absolute instant.</returns>
    internal static bool Aware(object value) => value is DateTimeOffset or SqlExtendedTemporal { IsAware: true } or NanosecondTimestamp { IsAdjustedToUtc: true };

    /// <summary>Normalizes an exact finite temporal value to its epoch count.</summary>
    /// <param name="value">Finite date or timestamp.</param>
    /// <returns>Signed nanoseconds.</returns>
    /// <exception cref="FormatException">The input is not a finite calendar value.</exception>
    internal static Int128 EpochNanoseconds(object value) => value switch
    {
        DateOnly date => (Int128)(date.DayNumber - UnixDayNumber) * NanosPerDay,
        DateTime time => (Int128)(time.Ticks - DateTime.UnixEpoch.Ticks) * NanosPerTick,
        DateTimeOffset time => (Int128)(time.UtcTicks - DateTime.UnixEpoch.Ticks) * NanosPerTick,
        SqlExtendedTemporal time => time.Nanoseconds,
        NanosecondTimestamp time => time.NanosecondsSinceUnixEpoch,
        _ => throw new FormatException("Expected a date or timestamp."),
    };

    /// <summary>Orders comparable temporal values, including infinities.</summary>
    /// <param name="left">First temporal value.</param>
    /// <param name="right">Second temporal value.</param>
    /// <returns>Relative order.</returns>
    /// <exception cref="InvalidOperationException">The operands use incompatible timelines.</exception>
    internal static int Compare(object left, object right)
    {
        if (Aware(left) != Aware(right))
        {
            throw new InvalidOperationException("Cannot compare aware and unzoned temporal values without a cast.");
        }

        Align(ref left, ref right);
        var a = InfinitySign(left);
        var b = InfinitySign(right);
        return a == 0 && b == 0 ? EpochNanoseconds(left).CompareTo(EpochNanoseconds(right)) : a.CompareTo(b);
    }

    /// <summary>Moves a UTC clock to session wall time when the other operand is unzoned.</summary>
    /// <param name="left">First operand.</param>
    /// <param name="right">Second operand.</param>
    internal static void Align(ref object left, ref object right)
    {
        if (left is DateTime { Kind: DateTimeKind.Utc } == right is DateTime { Kind: DateTimeKind.Utc })
        {
            return;
        }

        left = SqlSessionZone.Civil(left);
        right = SqlSessionZone.Civil(right);
    }

    /// <summary>Hashes the same canonical temporal value used for comparison.</summary>
    /// <param name="value">Temporal value.</param>
    /// <returns>Canonical hash.</returns>
    internal static int Hash(object value)
    {
        var infinity = InfinitySign(value);
        return infinity == 0 ? HashCode.Combine(Aware(value), EpochNanoseconds(value is DateTime ? SqlSessionZone.Civil(value) : value)) : HashCode.Combine(Aware(value), infinity);
    }

    /// <summary>Uses the narrower calendar field type when it can represent the result.</summary>
    /// <param name="number">Exact calendar field.</param>
    /// <returns>Boxed field.</returns>
    internal static object CalendarNumber(long number) => number is >= int.MinValue and <= int.MaxValue ? (object)(int)number : number;

    /// <summary>Formats the clock and its exact fractional second.</summary>
    /// <param name="clock">Nanoseconds since midnight.</param>
    /// <returns>Canonical clock text.</returns>
    private static string ClockText(long clock)
    {
        var text = string.Create(CultureInfo.InvariantCulture, $"{clock / NanosPerHour:D2}:{(clock % NanosPerHour) / NanosPerMinute:D2}:{(clock % NanosPerMinute) / NanosPerSecond:D2}");
        var fraction = clock % NanosPerSecond;
        return fraction == 0 ? text : $"{text}.{fraction.ToString("D9", CultureInfo.InvariantCulture).TrimEnd('0')}";
    }

    /// <summary>Returns the sign of a non-finite value or zero for a finite value.</summary>
    /// <param name="value">Temporal value.</param>
    /// <returns>Signed infinity rank.</returns>
    private static int InfinitySign(object value) => value is SqlExtendedTemporal { IsInfinite: true } time ? Math.Sign(time.Count) : 0;
}
