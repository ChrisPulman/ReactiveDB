// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;
using System.Globalization;
using System.Numerics;

namespace ReactiveDB.UI.Data.Editing;

/// <summary>Compares values by content, because arrays, lists and numbers of different widths are never equal by reference or type.</summary>
internal static class ValueComparer
{
    /// <summary>Hash of a missing value.</summary>
    private const int NullHash = 0x5bd1e995;

    /// <summary>Start of a binary value that is written as text.</summary>
    private const string Hexadecimal = "0x";

    /// <summary>Reports whether two values read from sources with the same types hold the same content.</summary>
    /// <param name="left">First value.</param>
    /// <param name="right">Second value.</param>
    /// <returns>Whether the content is equal.</returns>
    internal static bool Same(object? left, object? right)
    {
        if (left is null || right is null)
        {
            return left is null && right is null;
        }

        // An interval of one month equals thirty days, although they are stored differently.
        return left is Interval
            ? right is Interval && left.ToString() == right.ToString()
            : ReferenceEquals(left, right) || left.Equals(right) || SameContent(left, right);
    }

    /// <summary>Reports whether two values from different kinds of source mean the same, for example a date and its ISO text.</summary>
    /// <param name="left">First value.</param>
    /// <param name="right">Second value.</param>
    /// <returns>Whether the meaning is equal.</returns>
    internal static bool Equivalent(object? left, object? right) => Same(left, right) || (left, right) switch
    {
        (null, _) or (_, null) => false,
        (string text, not string) => Means(text, right),
        (not string, string text) => Means(text, left),
        (bool flag, _) => TryNumber(right, out var number) && number == (flag ? 1 : 0),
        (_, bool flag) => TryNumber(left, out var number) && number == (flag ? 1 : 0),
        _ => false,
    };

    /// <summary>Compares two rows column by column.</summary>
    /// <param name="left">First row.</param>
    /// <param name="right">Second row.</param>
    /// <param name="count">Number of columns. Missing trailing values are null.</param>
    /// <returns>Whether every value has the same content.</returns>
    internal static bool SameRow(object?[] left, object?[] right, int count)
    {
        for (var column = 0; column < count; column++)
        {
            if (!Same(At(left, column), At(right, column)))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Reads a value that a short row can omit.</summary>
    /// <param name="row">Row values.</param>
    /// <param name="column">Zero-based column.</param>
    /// <returns>The value, or null.</returns>
    internal static object? At(object?[] row, int column) => column < row.Length ? row[column] : null;

    /// <summary>Computes a hash that is equal for values with the same content.</summary>
    /// <param name="value">Stored value.</param>
    /// <returns>The hash, stable while the program runs.</returns>
    internal static int Hash(object? value) => value switch
    {
        null => NullHash,
        string text => text.GetHashCode(StringComparison.Ordinal),
        byte[] bytes => HashBytes(bytes),
        Blob blob => HashBytes(blob.Bytes),
        IEnumerable items => HashItems(items),
        _ => TryReal(value, out var number) ? number.GetHashCode() : HashTime(value),
    };

    /// <summary>Converts any exact number.</summary>
    /// <param name="value">Candidate.</param>
    /// <param name="number">Exact value.</param>
    /// <returns>Whether the value is an exact number that a decimal can hold.</returns>
    internal static bool TryNumber(object value, out decimal number)
    {
        if (Convert.GetTypeCode(value) is (>= TypeCode.SByte and <= TypeCode.UInt64) or TypeCode.Decimal)
        {
            number = Convert.ToDecimal(value, CultureInfo.InvariantCulture);
            return true;
        }

        number = 0;
        if (value is not (Int128 or UInt128 or BigInteger or ExactDecimal))
        {
            return false;
        }

        // Parsing rounds digits that a decimal cannot hold, so the text is compared again.
        var text = CellText.Format(value);
        return decimal.TryParse(text, CultureInfo.InvariantCulture, out number) && CellText.Format(number) == text;
    }

    /// <summary>Converts any number to binary floating point.</summary>
    /// <param name="value">Candidate.</param>
    /// <param name="number">Nearest value.</param>
    /// <returns>Whether the value is a number.</returns>
    internal static bool TryReal(object value, out double number)
    {
        switch (value)
        {
            case double real:
            {
                number = real;
                return true;
            }

            case float single:
            {
                number = single;
                return true;
            }

            case Half half:
            {
                number = (double)half;
                return true;
            }

            case Int128 or UInt128 or BigInteger or ExactDecimal:
            {
                return double.TryParse(CellText.Format(value), CultureInfo.InvariantCulture, out number);
            }

            default:
            {
                var known = TryNumber(value, out var exact);
                number = (double)exact;
                return known;
            }
        }
    }

    /// <summary>Compares values whose types have no useful equality of their own or differ between drivers.</summary>
    /// <param name="left">First value.</param>
    /// <param name="right">Second value.</param>
    /// <returns>Whether the content is equal.</returns>
    private static bool SameContent(object left, object right) => (left, right) switch
    {
        (string, _) or (_, string) => false,
        (byte[] or Blob, byte[] or Blob) => Bytes(left).SequenceEqual(Bytes(right)),
        (DateOnly day, DateTime time) => day.ToDateTime(TimeOnly.MinValue) == time,
        (DateTime time, DateOnly day) => day.ToDateTime(TimeOnly.MinValue) == time,
        (DateTimeOffset instant, DateTime { Kind: DateTimeKind.Utc } time) => instant.UtcDateTime == time,
        (DateTime { Kind: DateTimeKind.Utc } time, DateTimeOffset instant) => instant.UtcDateTime == time,
        (TimeSpan span, TimeOnly time) => time.ToTimeSpan() == span,
        (TimeOnly time, TimeSpan span) => time.ToTimeSpan() == span,
        (IEnumerable first, IEnumerable second) => SameItems(first, second),
        _ => SamePair(left, right) || SameNumber(left, right),
    };

    /// <summary>Compares two entries of a map or structure.</summary>
    /// <param name="left">First entry.</param>
    /// <param name="right">Second entry.</param>
    /// <returns>Whether names and values are equal.</returns>
    private static bool SamePair(object left, object right) => (left, right) switch
    {
        (KeyValuePair<string, object?> first, KeyValuePair<string, object?> second) => first.Key == second.Key && Same(first.Value, second.Value),
        (KeyValuePair<object, object?> first, KeyValuePair<object, object?> second) => Same(first.Key, second.Key) && Same(first.Value, second.Value),
        _ => false,
    };

    /// <summary>Compares numbers of different types.</summary>
    /// <param name="left">First value.</param>
    /// <param name="right">Second value.</param>
    /// <returns>Whether both are numbers of the same size.</returns>
    private static bool SameNumber(object left, object right)
    {
        if (TryNumber(left, out var first) && TryNumber(right, out var second))
        {
            return first == second;
        }

        if (!TryReal(left, out var real) || !TryReal(right, out var other) || real.CompareTo(other) != 0)
        {
            return false;
        }

        // Exact numbers can have more digits than a real number, which would hide a difference at the end.
        return IsReal(left) || IsReal(right) || Digits(left) == Digits(right);
    }

    /// <summary>Reports whether a number has binary fractions.</summary>
    /// <param name="value">Number.</param>
    /// <returns>Whether the value is a real number.</returns>
    private static bool IsReal(object value) => value is double or float or Half;

    /// <summary>Writes an exact number without zeros at its end.</summary>
    /// <param name="value">Exact number.</param>
    /// <returns>Its digits.</returns>
    private static string Digits(object value)
    {
        var text = CellText.Format(value);
        return text.Contains('.', StringComparison.Ordinal) ? text.TrimEnd('0').TrimEnd('.') : text;
    }

    /// <summary>Compares two sequences.</summary>
    /// <param name="left">First sequence.</param>
    /// <param name="right">Second sequence.</param>
    /// <returns>Whether every element has the same content.</returns>
    private static bool SameItems(IEnumerable left, IEnumerable right)
    {
        var first = left.GetEnumerator();
        var second = right.GetEnumerator();
        while (first.MoveNext())
        {
            if (!second.MoveNext() || !Same(first.Current, second.Current))
            {
                return false;
            }
        }

        return !second.MoveNext();
    }

    /// <summary>Reports whether text describes a typed value.</summary>
    /// <param name="text">Text value.</param>
    /// <param name="value">Typed value.</param>
    /// <returns>Whether both mean the same.</returns>
    private static bool Means(string text, object? value) => value switch
    {
        null => false,
        byte[] or Blob => MeansBytes(text, Bytes(value)),
        Guid id => Guid.TryParse(text, out var parsed) && parsed == id,
        DateOnly or DateTime or DateTimeOffset or TimeOnly => MeansTime(text, value),
        _ when TryNumber(value, out var number) => decimal.TryParse(text, CultureInfo.InvariantCulture, out var exact) && exact == number,
        _ => CellText.Format(value) == text,
    };

    /// <summary>Reports whether text describes a binary value in the form that the grid shows and exports write.</summary>
    /// <param name="text">Text value.</param>
    /// <param name="bytes">Binary value.</param>
    /// <returns>Whether the text has the digits of these bytes.</returns>
    private static bool MeansBytes(string text, ReadOnlySpan<byte> bytes) =>
        text.Length == Hexadecimal.Length + bytes.Length + bytes.Length
        && text.StartsWith(Hexadecimal, StringComparison.OrdinalIgnoreCase)
        && text.AsSpan(Hexadecimal.Length).Equals(Convert.ToHexString(bytes), StringComparison.OrdinalIgnoreCase);

    /// <summary>Reports whether text describes a date or time.</summary>
    /// <param name="text">Text value.</param>
    /// <param name="value">Date or time.</param>
    /// <returns>Whether both mean the same.</returns>
    private static bool MeansTime(string text, object value) => value switch
    {
        DateOnly day => TryTime(text, out var parsed) && parsed == day.ToDateTime(TimeOnly.MinValue),
        DateTime time => TryTime(text, out var parsed) && parsed == time,
        DateTimeOffset instant => DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsed) && parsed == instant,
        TimeOnly time => TimeOnly.TryParse(text, CultureInfo.InvariantCulture, out var parsed) && parsed == time,
        _ => false,
    };

    /// <summary>Reads ISO date and time text.</summary>
    /// <param name="text">Text value.</param>
    /// <param name="time">Local value.</param>
    /// <returns>Whether the text is a date.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static bool TryTime(string text, out DateTime time) =>
        DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.NoCurrentDateDefault, out time);

    /// <summary>Gets the content of a binary value.</summary>
    /// <param name="value">Byte array or engine value.</param>
    /// <returns>Its bytes.</returns>
    private static ReadOnlySpan<byte> Bytes(object value) => value is Blob blob ? blob.Bytes : (byte[])value;

    /// <summary>Hashes dates by their position in time, and any other value by its own rule.</summary>
    /// <param name="value">Stored value.</param>
    /// <returns>The hash.</returns>
    private static int HashTime(object value) => value switch
    {
        Interval => value.ToString()!.GetHashCode(StringComparison.Ordinal),
        DateTimeOffset instant => instant.UtcTicks.GetHashCode(),
        DateTime time => time.Ticks.GetHashCode(),
        DateOnly day => day.ToDateTime(TimeOnly.MinValue).Ticks.GetHashCode(),
        _ => value.GetHashCode(),
    };

    /// <summary>Hashes binary content.</summary>
    /// <param name="bytes">Content.</param>
    /// <returns>The hash.</returns>
    private static int HashBytes(ReadOnlySpan<byte> bytes)
    {
        var hash = default(HashCode);
        hash.AddBytes(bytes);
        return hash.ToHashCode();
    }

    /// <summary>Hashes the elements of a sequence in order.</summary>
    /// <param name="items">Sequence.</param>
    /// <returns>The hash.</returns>
    private static int HashItems(IEnumerable items)
    {
        var hash = default(HashCode);
        foreach (var item in items)
        {
            hash.Add(item switch
            {
                KeyValuePair<string, object?> pair => HashCode.Combine(Hash(pair.Key), Hash(pair.Value)),
                KeyValuePair<object, object?> pair => HashCode.Combine(Hash(pair.Key), Hash(pair.Value)),
                _ => Hash(item),
            });
        }

        return hash.ToHashCode();
    }
}
