// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;
using System.Globalization;

namespace ReactiveDB.UI.Data.Schema;

/// <summary>Writes values for PostgreSQL.</summary>
internal static class PostgreSqlLiteral
{
    /// <summary>Date and time without an offset.</summary>
    private const string TimestampPattern = "yyyy-MM-dd HH:mm:ss.FFFFFF";

    /// <summary>Time of day.</summary>
    private const string TimePattern = "HH:mm:ss.FFFFFF";

    /// <summary>Date type.</summary>
    private const string Date = "date";

    /// <summary>Currency type, which PostgreSQL never compares with a number.</summary>
    private const string Money = "money";

    /// <summary>Date without a time.</summary>
    private const string DatePattern = "yyyy-MM-dd";

    /// <summary>Value syntax.</summary>
    private static readonly LiteralSyntax Values = new(
        Text,
        static (value, _) => value ? "TRUE" : "FALSE",
        static (digits, _) => $"decode('{digits}', 'hex')",
        static (digits, type) => IsReal(type) || type == Money ? $"CAST('{digits}' AS {type})" : digits,
        Real)
    {
        Date = Write,
        Time = static (value, _) => $"TIME '{SqlLiteral.Text(value, TimePattern)}'",
        Timestamp = Write,
        Instant = static (value, _) => $"TIMESTAMPTZ '{SqlLiteral.Text(value, $"{TimestampPattern}zzz")}'",
        Duration = Write,
        Identifier = static (value, _) => $"UUID '{value}'",
        Other = Other,
    };

    /// <summary>Writes a value.</summary>
    /// <param name="value">CLR value, or null.</param>
    /// <param name="type">Declared column type, or null.</param>
    /// <returns>The SQL literal.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string Format(object? value, string? type) => SqlLiteral.Write(Values, value, type);

    /// <summary>Writes text. A backslash has the same meaning under every server setting only in the escaped form.</summary>
    /// <param name="text">Text.</param>
    /// <returns>The SQL literal.</returns>
    /// <exception cref="ArgumentException">The text contains a zero character.</exception>
    private static string Text(string text)
    {
        Require.That(!text.Contains('\0', StringComparison.Ordinal), "PostgreSQL cannot store a zero character in text.");
        return text.Contains('\\', StringComparison.Ordinal) ? $"E{SqlName.Literal(text.Replace("\\", "\\\\", StringComparison.Ordinal))}" : SqlName.Literal(text);
    }

    /// <summary>Writes text. Values of a type of the user need its name, because PostgreSQL would guess another one in a comparison.</summary>
    /// <param name="text">Text.</param>
    /// <param name="type">Declared type, or null.</param>
    /// <returns>The SQL literal.</returns>
    private static string Text(string text, string? type) => type is null || PostgreSqlTypes.IsReadable(type) ? Text(text) : $"CAST({Text(text)} AS {type})";

    /// <summary>Reports whether a type holds approximate numbers.</summary>
    /// <param name="type">Declared type, or null.</param>
    /// <returns>Whether it does.</returns>
    private static bool IsReal(string? type) => type is not null && PostgreSqlTypes.Shape(type).Family is TypeFamily.Real;

    /// <summary>Writes an approximate number. Without a type PostgreSQL would read an exact one, which is not equal to it.</summary>
    /// <param name="number">Number.</param>
    /// <param name="digits">Shortest digits.</param>
    /// <param name="type">Declared type, or null.</param>
    /// <returns>The SQL literal.</returns>
    private static string Real(double number, string digits, string? type)
    {
        var isExact = type is not null && !IsReal(type) && double.IsFinite(number);
        var text = number switch
        {
            double.PositiveInfinity => "Infinity",
            double.NegativeInfinity => "-Infinity",
            _ => digits,
        };
        return isExact ? digits : $"CAST('{text}' AS {(IsReal(type) ? type : "double precision")})";
    }

    /// <summary>Writes a date.</summary>
    /// <param name="value">Date.</param>
    /// <param name="type">Declared type, or null.</param>
    /// <returns>The SQL literal.</returns>
    private static string Write(DateOnly value, string? type) =>
        type is null || PostgreSqlTypes.Standard(type) is Date
            ? $"DATE '{SqlLiteral.Text(value, DatePattern)}'"
            : Write(value.ToDateTime(TimeOnly.MinValue), type);

    /// <summary>Writes a date with a time. The provider reads values with a time zone in UTC.</summary>
    /// <param name="value">Value.</param>
    /// <param name="type">Declared type, or null.</param>
    /// <returns>The SQL literal.</returns>
    private static string Write(DateTime value, string? type)
    {
        var text = SqlLiteral.Text(value, TimestampPattern);
        TypeFamily? family = type is null ? null : PostgreSqlTypes.Shape(type).Family;
        return family switch
        {
            TypeFamily.Date => $"DATE '{SqlLiteral.Text(value, DatePattern)}'",
            TypeFamily.Instant => $"TIMESTAMPTZ '{text}+00:00'",
            null when value.Kind is DateTimeKind.Utc => $"TIMESTAMPTZ '{text}+00:00'",
            _ => $"TIMESTAMP '{text}'",
        };
    }

    /// <summary>Writes a duration, or a time of day for a column that holds one.</summary>
    /// <param name="value">Duration.</param>
    /// <param name="type">Declared type, or null.</param>
    /// <returns>The SQL literal.</returns>
    private static string Write(TimeSpan value, string? type)
    {
        if (type is not null && PostgreSqlTypes.Shape(type).Family is TypeFamily.Time)
        {
            return $"TIME '{SqlLiteral.Text(TimeOnly.FromTimeSpan(value), TimePattern)}'";
        }

        var microseconds = value.Ticks / TimeSpan.TicksPerMicrosecond;
        return string.Create(CultureInfo.InvariantCulture, $"INTERVAL '{microseconds} microseconds'");
    }

    /// <summary>Writes an array, or a value of a type that only PostgreSQL has.</summary>
    /// <param name="value">Value.</param>
    /// <param name="type">Declared type, or null.</param>
    /// <returns>The SQL expression, or null when the type is needed and unknown.</returns>
    private static string? Other(object value, string? type)
    {
        if (type is null)
        {
            return null;
        }

        if (value is BitArray bits)
        {
            return $"CAST('{Bits(bits)}' AS {type})";
        }

        if (!PostgreSqlTypes.IsArray(type) || value is not IList items)
        {
            return $"CAST({Text(string.Create(CultureInfo.InvariantCulture, $"{value}"))} AS {type})";
        }

        var element = type.TrimEnd()[..^"[]".Length];
        var parts = new List<string>(items.Count);
        foreach (var item in items)
        {
            parts.Add(Format(item, element));
        }

        return parts.Count == 0 ? $"CAST('{{}}' AS {type})" : $"CAST(ARRAY[{string.Join(SqlList.Comma, parts)}] AS {type})";
    }

    /// <summary>Formats bits.</summary>
    /// <param name="bits">Bits.</param>
    /// <returns>One digit for each.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Bits(BitArray bits) => string.Create(bits.Length, bits, static (target, source) =>
    {
        for (var index = 0; index < target.Length; index++)
        {
            target[index] = source[index] ? '1' : '0';
        }
    });
}
