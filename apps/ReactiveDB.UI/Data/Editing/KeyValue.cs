// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Numerics;

namespace ReactiveDB.UI.Data.Editing;

/// <summary>
/// Orders the values of keys the same way for every source: numbers by size, text by its Unicode code points, binary values byte by byte,
/// and dates and times by the moment. Every source can sort in this order when it is told not to use the rules of a language.
/// </summary>
internal static class KeyValue
{
    /// <summary>First code unit of a pair that encodes one character outside the basic plane.</summary>
    private const char FirstSurrogate = '\uD800';

    /// <summary>First code unit after those pairs.</summary>
    private const char AfterSurrogates = '\uE000';

    /// <summary>Distance that places pairs after every other code unit, where their code points are.</summary>
    private const int SurrogateShift = 0x2000;

    /// <summary>Distance that closes the gap that the pairs leave.</summary>
    private const int GapShift = 0x800;

    /// <summary>Kinds of values. A different kind on each side cannot be ordered.</summary>
    private enum Kind
    {
        /// <summary>Numbers and flags.</summary>
        Number = 0,

        /// <summary>Text, and values that are compared as text.</summary>
        Text = 1,

        /// <summary>Binary values.</summary>
        Binary = 2,

        /// <summary>Dates and times.</summary>
        Moment = 3,

        /// <summary>Times of day and durations.</summary>
        Duration = 4,

        /// <summary>UUID values.</summary>
        Identifier = 5,
    }

    /// <summary>Converts a value to the type in which it is compared.</summary>
    /// <param name="value">Value of any source.</param>
    /// <returns>A number, text, bytes, a time in UTC, a duration or a UUID.</returns>
    internal static object Normalize(object value) => value switch
    {
        string or byte[] or TimeSpan or Guid => value,
        bool flag => flag ? 1M : 0M,
        Blob blob => blob.Bytes.ToArray(),
        DateOnly day => day.ToDateTime(TimeOnly.MinValue),
        DateTimeOffset instant => DateTime.SpecifyKind(instant.UtcDateTime, DateTimeKind.Unspecified),
        DateTime time => DateTime.SpecifyKind(time, DateTimeKind.Unspecified),
        TimeOnly time => time.ToTimeSpan(),
        _ => ValueComparer.TryReal(value, out _) ? value : CellText.Format(value),
    };

    /// <summary>Reports whether two normalized values can be ordered.</summary>
    /// <param name="left">First value.</param>
    /// <param name="right">Second value.</param>
    /// <returns>Whether both are of the same kind.</returns>
    internal static bool Fit(object left, object right) => KindOf(left) == KindOf(right);

    /// <summary>Orders two normalized values.</summary>
    /// <param name="left">First value.</param>
    /// <param name="right">Second value.</param>
    /// <returns>A negative number, zero or a positive number.</returns>
    internal static int Compare(object left, object right)
    {
        var kind = KindOf(left);
        var difference = kind.CompareTo(KindOf(right));
        return difference != 0 ? difference : kind switch
        {
            Kind.Number => CompareNumbers(left, right),
            Kind.Text => CompareText((string)left, (string)right),
            Kind.Binary => ((byte[])left).AsSpan().SequenceCompareTo((byte[])right),
            Kind.Moment => ((DateTime)left).CompareTo((DateTime)right),
            Kind.Duration => ((TimeSpan)left).CompareTo((TimeSpan)right),
            _ => ((Guid)left).CompareTo((Guid)right),
        };
    }

    /// <summary>Orders text by code points, which is also the order of its UTF-8 bytes.</summary>
    /// <param name="left">First text.</param>
    /// <param name="right">Second text.</param>
    /// <returns>A negative number, zero or a positive number.</returns>
    internal static int CompareText(string left, string right)
    {
        var length = left.AsSpan().CommonPrefixLength(right);
        return length == left.Length || length == right.Length
            ? left.Length.CompareTo(right.Length)
            : Place(left[length]).CompareTo(Place(right[length]));
    }

    /// <summary>Gets the kind of a normalized value.</summary>
    /// <param name="value">Value.</param>
    /// <returns>The kind.</returns>
    private static Kind KindOf(object value) => value switch
    {
        string => Kind.Text,
        byte[] => Kind.Binary,
        DateTime => Kind.Moment,
        TimeSpan => Kind.Duration,
        Guid => Kind.Identifier,
        _ => Kind.Number,
    };

    /// <summary>Gets the place of a code unit in the order of code points.</summary>
    /// <param name="unit">Code unit.</param>
    /// <returns>A number that is larger for a later character.</returns>
    private static int Place(char unit) => unit switch
    {
        < FirstSurrogate => unit,
        < AfterSurrogates => unit + SurrogateShift,
        _ => unit - GapShift,
    };

    /// <summary>Orders two numbers of any type.</summary>
    /// <param name="left">First number.</param>
    /// <param name="right">Second number.</param>
    /// <returns>A negative number, zero or a positive number.</returns>
    private static int CompareNumbers(object left, object right)
    {
        if (ValueComparer.TryNumber(left, out var first) && ValueComparer.TryNumber(right, out var second))
        {
            return first.CompareTo(second);
        }

        _ = ValueComparer.TryReal(left, out var real);
        _ = ValueComparer.TryReal(right, out var other);

        // Whole numbers of many digits can round to the same real number.
        return real.CompareTo(other) is var order && order == 0 && TryWhole(left, out var whole) && TryWhole(right, out var next) ? whole.CompareTo(next) : order;
    }

    /// <summary>Reads a whole number of any size.</summary>
    /// <param name="value">Number.</param>
    /// <param name="number">Exact value.</param>
    /// <returns>Whether the number is whole.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static bool TryWhole(object value, out BigInteger number) =>
        BigInteger.TryParse(CellText.Format(value), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out number);
}
