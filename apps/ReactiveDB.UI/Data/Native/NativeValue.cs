// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using System.Text.Json;

namespace ReactiveDB.UI.Data.Native;

/// <summary>Converts values to the type declared for a ReactiveDB column without losing anything silently.</summary>
internal static class NativeValue
{
    /// <summary>Digits that a decimal always keeps.</summary>
    private const int DecimalDigits = 28;

    /// <summary>Accepted forms of a date.</summary>
    private static readonly string[] DateFormats = ["yyyy-MM-dd", "yyyy/MM/dd", "yyyyMMdd"];

    /// <summary>Value types that parameters accept.</summary>
    private static readonly HashSet<Type> Parameters =
    [
        typeof(string), typeof(bool), typeof(int), typeof(long), typeof(double), typeof(decimal), typeof(Int128), typeof(Guid), typeof(DateOnly), typeof(TimeOnly),
        typeof(DateTime), typeof(DateTimeOffset), typeof(Interval),
    ];

    /// <summary>Words that mean yes.</summary>
    private static readonly HashSet<string> TrueWords = NativeWords.Set("true", "t", "yes", "y", "on", "1");

    /// <summary>Words that mean no.</summary>
    private static readonly HashSet<string> FalseWords = NativeWords.Set("false", "f", "no", "n", "off", "0");

    /// <summary>Whole number types and the values they hold.</summary>
    private static readonly Dictionary<string, (Int128 Minimum, Int128 Maximum)> Integers = new(StringComparer.OrdinalIgnoreCase)
    {
        ["TINYINT"] = (sbyte.MinValue, sbyte.MaxValue),
        ["SMALLINT"] = (short.MinValue, short.MaxValue),
        ["INTEGER"] = (int.MinValue, int.MaxValue),
        ["INT"] = (int.MinValue, int.MaxValue),
        ["BIGINT"] = (long.MinValue, long.MaxValue),
        ["HUGEINT"] = (Int128.MinValue, Int128.MaxValue),
        ["UTINYINT"] = (byte.MinValue, byte.MaxValue),
        ["USMALLINT"] = (ushort.MinValue, ushort.MaxValue),
        ["UINTEGER"] = (uint.MinValue, uint.MaxValue),
        ["UBIGINT"] = (ulong.MinValue, ulong.MaxValue),
    };

    /// <summary>Other types by name.</summary>
    private static readonly Dictionary<string, NativeType> Types = new(StringComparer.OrdinalIgnoreCase)
    {
        ["VARCHAR"] = NativeType.Text,
        ["TEXT"] = NativeType.Text,
        ["STRING"] = NativeType.Text,
        ["CHAR"] = NativeType.Text,
        ["BOOLEAN"] = NativeType.Boolean,
        ["BOOL"] = NativeType.Boolean,
        ["DECIMAL"] = NativeType.Decimal,
        ["NUMERIC"] = NativeType.Decimal,
        ["DOUBLE"] = NativeType.Real,
        ["REAL"] = NativeType.Real,
        ["FLOAT"] = NativeType.Real,
        ["DATE"] = NativeType.Date,
        ["TIME"] = NativeType.Time,
        ["TIMESTAMP"] = NativeType.Timestamp,
        ["DATETIME"] = NativeType.Timestamp,
        ["TIMESTAMPTZ"] = NativeType.Instant,
        ["TIMESTAMP WITH TIME ZONE"] = NativeType.Instant,
        ["UUID"] = NativeType.Identifier,
        ["BLOB"] = NativeType.Binary,
        ["BYTEA"] = NativeType.Binary,
        ["STRUCT"] = NativeType.Nested,
        ["MAP"] = NativeType.Nested,
    };

    /// <summary>Finds the group of a declared type.</summary>
    /// <param name="declared">Declared type.</param>
    /// <returns>The group.</returns>
    internal static NativeType Classify(string declared)
    {
        if (declared.TrimEnd().EndsWith(']'))
        {
            return NativeType.Nested;
        }

        var name = BaseName(declared);
        return Integers.ContainsKey(name) ? NativeType.Integer : Types.GetValueOrDefault(name);
    }

    /// <summary>Converts one value.</summary>
    /// <param name="value">Source value.</param>
    /// <param name="type">Group of the declared type.</param>
    /// <param name="declared">Declared type.</param>
    /// <returns>A value that the database stores unchanged. Bytes become hexadecimal text.</returns>
    /// <exception cref="FormatException">The value does not fit.</exception>
    internal static object? Convert(object? value, NativeType type, string declared)
    {
        var source = RowShape.Normalize(value);
        var keepsBlanks = type is NativeType.Text or NativeType.Other or NativeType.Binary;
        if (source is null || (!keepsBlanks && source is string text && string.IsNullOrWhiteSpace(text)))
        {
            return null;
        }

        return type switch
        {
            NativeType.Text => Text(source),
            NativeType.Boolean => Boolean(source),
            NativeType.Integer => Shrink(Integer(source, declared)),
            NativeType.Decimal => Number(source),
            NativeType.Real => Real(source),
            NativeType.Date => Date(source),
            NativeType.Time => Time(source),
            NativeType.Timestamp => Timestamp(source),
            NativeType.Instant => Instant(source),
            NativeType.Identifier => source is Guid ? source : Guid.Parse(CellText.Format(source)),
            NativeType.Binary => System.Convert.ToHexString(Binary(source)),
            NativeType.Nested => source is string json ? Json(json) : source,
            _ => Other(source),
        };
    }

    /// <summary>Converts to text that keeps the time of a timestamp at midnight.</summary>
    /// <param name="value">Source value.</param>
    /// <returns>The text.</returns>
    internal static string Text(object value) => value is DateTime time ? time.ToString("yyyy-MM-dd HH:mm:ss.FFFFFFF", CultureInfo.InvariantCulture) : CellText.Format(value);

    /// <summary>Gets a type name without its arguments.</summary>
    /// <param name="declared">Declared type.</param>
    /// <returns>The bare name.</returns>
    private static string BaseName(string declared)
    {
        var end = declared.IndexOf('(', StringComparison.Ordinal);
        return (end < 0 ? declared : declared[..end]).Trim();
    }

    /// <summary>Creates the error for a value that does not fit.</summary>
    /// <returns>The error, which the caller completes with the row and column.</returns>
    private static FormatException Unfit() => new("The value does not fit.");

    /// <summary>Reads the JSON text of a list, structure or map.</summary>
    /// <param name="text">JSON text.</param>
    /// <returns>The parsed value.</returns>
    /// <exception cref="FormatException">The text is not a JSON list or object.</exception>
    private static JsonElement Json(string text)
    {
        try
        {
            using var document = JsonDocument.Parse(text);
            return document.RootElement.ValueKind is JsonValueKind.Array or JsonValueKind.Object ? document.RootElement.Clone() : throw Unfit();
        }
        catch (JsonException error)
        {
            throw new FormatException(error.Message, error);
        }
    }

    /// <summary>Converts words and the numbers zero and one.</summary>
    /// <param name="value">Source value.</param>
    /// <returns>True or false.</returns>
    private static object Boolean(object value)
    {
        if (value is bool)
        {
            return value;
        }

        var word = CellText.Format(value).Trim();
        return TrueWords.Contains(word) || (FalseWords.Contains(word) ? false : throw Unfit());
    }

    /// <summary>Converts to a whole number and refuses fractions, which the database would round.</summary>
    /// <param name="value">Source value.</param>
    /// <param name="declared">Declared type.</param>
    /// <returns>The number.</returns>
    private static Int128 Integer(object value, string declared)
    {
        var (minimum, maximum) = Integers[BaseName(declared)];
        var number = value switch
        {
            bool flag => flag ? 1 : 0,
            int small => small,
            long large => large,
            Int128 huge => huge,
            double real when double.IsInteger(real) && Math.Abs(real) < long.MaxValue => (Int128)real,
            decimal exact when decimal.IsInteger(exact) => (Int128)exact,
            _ => Int128.Parse(CellText.Format(value), NumberStyles.Integer, CultureInfo.InvariantCulture),
        };
        return number >= minimum && number <= maximum ? number : throw Unfit();
    }

    /// <summary>Uses the common type that holds a whole number.</summary>
    /// <param name="number">Whole number.</param>
    /// <returns>The same number.</returns>
    private static object Shrink(Int128 number)
    {
        if (number < long.MinValue || number > long.MaxValue)
        {
            return number;
        }

        var common = (long)number;
        return common is >= int.MinValue and <= int.MaxValue ? (int)common : (object)common;
    }

    /// <summary>Converts to an exact number.</summary>
    /// <param name="value">Source value.</param>
    /// <returns>The number, or text when it has more digits than a decimal.</returns>
    private static object Number(object value) => value switch
    {
        decimal or int or long => value,
        bool flag => flag ? 1 : 0,
        double real => (decimal)real,

        // A decimal rounds the digits that it cannot hold.
        _ when ExactDecimal.TryParse(CellText.Format(value).Trim(), out var exact) => exact.Precision <= DecimalDigits ? exact.ToDecimal() : exact.ToString(),
        _ when decimal.TryParse(CellText.Format(value), NumberStyles.Float, CultureInfo.InvariantCulture, out var number) => number,
        _ => throw Unfit(),
    };

    /// <summary>Converts to an approximate number.</summary>
    /// <param name="value">Source value.</param>
    /// <returns>The number.</returns>
    private static object Real(object value) => value switch
    {
        double or float => value,
        bool flag => flag ? 1D : 0D,
        _ => double.Parse(CellText.Format(value), NumberStyles.Float, CultureInfo.InvariantCulture),
    };

    /// <summary>Converts to a date and refuses a time of day, which the database would drop.</summary>
    /// <param name="value">Source value.</param>
    /// <returns>The date.</returns>
    private static object Date(object value)
    {
        if (value is DateOnly)
        {
            return value;
        }

        if (value is not DateTime && DateOnly.TryParseExact(CellText.Format(value).Trim(), DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
        {
            return date;
        }

        var time = (DateTime)Timestamp(value);
        return TimeOnly.FromDateTime(time) == TimeOnly.MinValue ? DateOnly.FromDateTime(time) : throw Unfit();
    }

    /// <summary>Converts to a time of day.</summary>
    /// <param name="value">Source value.</param>
    /// <returns>The time.</returns>
    private static object Time(object value) => value switch
    {
        TimeOnly => value,
        TimeSpan span => TimeOnly.FromTimeSpan(span),
        DateTime time when DateOnly.FromDateTime(time) == DateOnly.MinValue => TimeOnly.FromDateTime(time),
        _ => TimeOnly.Parse(CellText.Format(value), CultureInfo.InvariantCulture),
    };

    /// <summary>Converts to a date with a time. A value with an offset is stored in universal time.</summary>
    /// <param name="value">Source value.</param>
    /// <returns>The timestamp.</returns>
    private static object Timestamp(object value) => value switch
    {
        DateTime => value,
        DateOnly date => date.ToDateTime(TimeOnly.MinValue),
        DateTimeOffset instant => instant.UtcDateTime,
        string text => DateTime.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AllowWhiteSpaces),
        _ => throw Unfit(),
    };

    /// <summary>Converts to a date with a time and an offset. A value without an offset is read as universal time.</summary>
    /// <param name="value">Source value.</param>
    /// <returns>The instant.</returns>
    private static object Instant(object value) => value switch
    {
        DateTimeOffset => value,
        DateTime time => new DateTimeOffset(DateTime.SpecifyKind(time, DateTimeKind.Utc)),
        DateOnly date => new DateTimeOffset(date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc)),
        string text => DateTimeOffset.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AllowWhiteSpaces),
        _ => throw Unfit(),
    };

    /// <summary>Converts to bytes. Text that starts with 0x is hexadecimal and other text is stored as UTF-8.</summary>
    /// <param name="value">Source value.</param>
    /// <returns>The bytes.</returns>
    private static byte[] Binary(object value)
    {
        if (value is byte[] bytes)
        {
            return bytes;
        }

        var text = CellText.Format(value);
        return text.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? System.Convert.FromHexString(text.AsSpan("0x".Length)) : Encoding.UTF8.GetBytes(text);
    }

    /// <summary>Keeps values that parameters accept and writes the others as text.</summary>
    /// <param name="value">Source value.</param>
    /// <returns>A value for a parameter.</returns>
    private static object Other(object value)
    {
        if (value is TimeSpan span)
        {
            return new Interval(0, 0, span.Ticks / TimeSpan.TicksPerMicrosecond);
        }

        return Parameters.Contains(value.GetType()) ? value : CellText.Format(value);
    }
}
