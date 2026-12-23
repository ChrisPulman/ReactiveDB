// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;

namespace ReactiveDB;

/// <summary>Reads a bounded CSV schema sample and streams the remaining records.</summary>
internal static partial class SqlFileCsv
{
    /// <summary>Maximum number of data records used for inference.</summary>
    private const int SampleRows = 256;

    /// <summary>Text reader buffer size.</summary>
    private const int BufferSize = 4096;

    /// <summary>Largest magnitude at which every integer is exactly representable as a double.</summary>
    private const long ExactDoubleInteger = 9_007_199_254_740_992;

    /// <summary>Text type declaration.</summary>
    private const string Varchar = "VARCHAR";

    /// <summary>Integer type declaration.</summary>
    private const string Bigint = "BIGINT";

    /// <summary>Floating point type declaration.</summary>
    private const string Double = "DOUBLE";

    /// <summary>Strict UTF-8 decoder.</summary>
    private static readonly UTF8Encoding Utf8 = new(true, true);

    /// <summary>Binds explicit column declarations through the standard SQL converter.</summary>
    /// <param name="columns">Optional named types.</param>
    /// <param name="names">Ordered column names.</param>
    /// <param name="types">Ordered type declarations.</param>
    /// <returns>Converters, or null when inference is required.</returns>
    /// <exception cref="FormatException">A declaration is invalid.</exception>
    private static SqlColumn[]? Declared(Dictionary<string, string>? columns, out string[] names, out string?[] types)
    {
        names = new string[columns?.Count ?? 0];
        types = new string?[names.Length];
        if (columns is null)
        {
            return null;
        }

        var result = new SqlColumn[columns.Count];
        var index = 0;
        foreach (var (name, type) in columns)
        {
            var column = new SqlColumn($"value {type}", [], []);
            if (!column.TypeName.Trim().Equals(type.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                throw new FormatException("CSV column declarations must contain only a SQL type.");
            }

            names[index] = name;
            types[index] = type;
            result[index] = column;
            index++;
        }

        return result;
    }

    /// <summary>Creates unique column names from the first record.</summary>
    /// <param name="first">First record.</param>
    /// <param name="header">Whether it contains names.</param>
    /// <returns>Ordered names.</returns>
    private static string[] Names(string?[] first, bool header)
    {
        var names = new string[first.Length];
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < names.Length; index++)
        {
            var name = header ? first[index] : null;
            if (string.IsNullOrWhiteSpace(name) || used.Contains(name))
            {
                name = $"column{index}";
            }

            var stem = name;
            var suffixLength = 0;
            while (!used.Add(name))
            {
                suffixLength++;
                name = stem.PadRight(stem.Length + suffixLength, '_');
            }

            names[index] = name;
        }

        return names;
    }

    /// <summary>Identifies an invariant scalar representation.</summary>
    /// <param name="text">Field text.</param>
    /// <param name="wide">Whether an integer outside the safe range was observed.</param>
    /// <returns>SQL declaration.</returns>
    private static string Kind(string text, ref bool wide)
    {
        if (bool.TryParse(text, out _))
        {
            return "BOOLEAN";
        }

        if (long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var integer))
        {
            wide |= integer is > ExactDoubleInteger or < -ExactDoubleInteger;
            return Bigint;
        }

        if (IsInteger(text))
        {
            return Varchar;
        }

        if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) && double.IsFinite(number))
        {
            return Double;
        }

        if (Time(text, out _))
        {
            return "TIME";
        }

        return Timestamp(text, out _) ? "TIMESTAMP" : Varchar;
    }

    /// <summary>Combines sampled types without changing text values.</summary>
    /// <param name="left">Existing type.</param>
    /// <param name="right">New type.</param>
    /// <returns>Common type.</returns>
    private static string Merge(string? left, string right)
    {
        if (left is null || left == right)
        {
            return right;
        }

        return left is Bigint or Double && right is Bigint or Double ? Double : Varchar;
    }

    /// <summary>Converts one non-null field using declared or inferred types.</summary>
    /// <param name="text">Input text.</param>
    /// <param name="type">Inferred SQL type.</param>
    /// <param name="column">Declared converter, if present.</param>
    /// <returns>SQL value.</returns>
    /// <exception cref="FormatException">The field does not match its type.</exception>
    private static object? ConvertField(string text, string? type, SqlColumn? column)
    {
        if (column is not null)
        {
            return column.ConvertValue(text);
        }

        return type switch
        {
            "BOOLEAN" => bool.TryParse(text, out var boolean) ? boolean : throw new FormatException("Expected a Boolean."),
            Bigint => long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var integer) ? integer : throw new FormatException("Expected an integer."),
            Double => TryDouble(text, out var number) ? number : throw new FormatException("Expected a finite representable number."),
            "TIME" => Time(text, out var time) ? time : throw new FormatException("Expected a time."),
            "TIMESTAMP" => Timestamp(text, out var timestamp) ? timestamp : throw new FormatException("Expected a timestamp."),
            _ => text,
        };
    }

    /// <summary>Recognizes integer literals without losing values outside the 64-bit domain.</summary>
    /// <param name="text">Field text.</param>
    /// <returns>Whether the field has integer syntax.</returns>
    private static bool IsInteger(string text)
    {
        var span = text.AsSpan().Trim();
        if (!span.IsEmpty && span[0] is '+' or '-')
        {
            span = span[1..];
        }

        if (span.IsEmpty)
        {
            return false;
        }

        foreach (var character in span)
        {
            if (!char.IsAsciiDigit(character))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Converts a finite double without rounding an integer-shaped field.</summary>
    /// <param name="text">Field text.</param>
    /// <param name="value">Parsed value.</param>
    /// <returns>Whether conversion is safe.</returns>
    private static bool TryDouble(string text, out double value)
    {
        if (IsInteger(text)
            && (!long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var integer)
                || integer > ExactDoubleInteger || integer < -ExactDoubleInteger))
        {
            value = default;
            return false;
        }

        return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && double.IsFinite(value);
    }

    /// <summary>Parses the supported invariant time formats.</summary>
    /// <param name="text">Field text.</param>
    /// <param name="value">Parsed value.</param>
    /// <returns>Whether parsing succeeded.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool Time(string text, out TimeOnly value) =>
        TimeOnly.TryParseExact(text, ["HH:mm:ss", "HH:mm:ss.FFFFFFF"], CultureInfo.InvariantCulture, DateTimeStyles.None, out value);

    /// <summary>Parses the supported invariant timestamp formats.</summary>
    /// <param name="text">Field text.</param>
    /// <param name="value">Parsed value.</param>
    /// <returns>Whether parsing succeeded.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool Timestamp(string text, out DateTime value) =>
        DateTime.TryParseExact(text, ["yyyy-MM-dd", "yyyy-MM-dd HH:mm:ss", "yyyy-MM-dd'T'HH:mm:ss"], CultureInfo.InvariantCulture, DateTimeStyles.None, out value);

    /// <summary>Rejects rows that differ in width from the first record.</summary>
    /// <param name="row">Parsed fields.</param>
    /// <param name="width">Expected field count.</param>
    /// <exception cref="FormatException">The record width differs.</exception>
    private static void CheckWidth(string?[] row, int width)
    {
        if (row.Length != width)
        {
            throw new FormatException("CSV width differs from the bound schema.");
        }
    }

    /// <summary>Returns an empty source for empty files.</summary>
    /// <returns>No rows.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static IAsyncEnumerable<object?[]> Empty() => Array.Empty<object?[]>().ToAsyncEnumerable();
}
