// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;

namespace ReactiveDB.UI.Data.Schema;

/// <summary>Writes values for SQL Server.</summary>
internal static class SqlServerLiteral
{
    /// <summary>Date without a time.</summary>
    private const string DatePattern = "yyyy-MM-dd";

    /// <summary>Time of day.</summary>
    private const string TimePattern = "HH:mm:ss.fffffff";

    /// <summary>Date with a time that every language setting reads alike.</summary>
    private const string TimestampPattern = "yyyy-MM-ddTHH:mm:ss";

    /// <summary>Characters of a number after its sign.</summary>
    private static readonly SearchValues<char> Digits = SearchValues.Create("0123456789.");

    /// <summary>Value syntax.</summary>
    private static readonly LiteralSyntax Values = new(
        Text,
        static (value, _) => value ? "1" : "0",
        static (digits, _) => $"0x{digits}",
        static (digits, _) => digits,
        Real)
    {
        Date = static (value, _) => $"CAST('{SqlLiteral.Text(value, DatePattern)}' AS date)",
        Time = static (value, _) => Write(value),
        Timestamp = Write,
        Instant = static (value, _) => $"CAST('{SqlLiteral.Text(value, $"{TimestampPattern}.fffffffzzz")}' AS datetimeoffset(7))",
        Duration = static (value, _) => Write(value),
        Identifier = static (value, _) => $"CAST('{value}' AS uniqueidentifier)",
    };

    /// <summary>Writes a value.</summary>
    /// <param name="value">CLR value, or null.</param>
    /// <param name="type">Declared column type, or null.</param>
    /// <returns>The SQL literal.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string Format(object? value, string? type) => SqlServerShape.Value(type, value, SqlLiteral.Write(Values, value, type));

    /// <summary>Writes national text.</summary>
    /// <param name="text">Text.</param>
    /// <returns>The SQL literal.</returns>
    internal static string National(string text) => $"N{SqlName.Literal(text)}";

    /// <summary>Writes text for a column. National text would prevent the use of an index on a column of another text type.</summary>
    /// <param name="text">Text.</param>
    /// <param name="type">Declared type, or null.</param>
    /// <returns>The SQL literal.</returns>
    private static string Text(string text, string? type)
    {
        // Text beside numbers of other rows would get the precision of one of them.
        if (type is not null && IsExact(text) && SqlServerTypes.Shape(type).Family is TypeFamily.Decimal)
        {
            return text;
        }

        var prefix = SqlServerTypes.IsNarrow(type) && System.Text.Ascii.IsValid(text) ? string.Empty : "N";

        // SQL Server removes a backslash together with the line break after it, unless they are in different literals.
        return prefix + SqlName.Literal(text)
            .Replace("\\\r\n", $"\\' + {prefix}'\r\n", StringComparison.Ordinal)
            .Replace("\\\n", $"\\' + {prefix}'\n", StringComparison.Ordinal);
    }

    /// <summary>Reports whether text is a number that no .NET type holds, or a shorter one.</summary>
    /// <param name="text">Text.</param>
    /// <returns>Whether it has only digits, a point between them and a sign before them.</returns>
    private static bool IsExact(string text)
    {
        var digits = text.AsSpan(text.StartsWith('-') ? 1 : 0);
        return !digits.IsEmpty && char.IsAsciiDigit(digits[0]) && !digits.ContainsAnyExcept(Digits) && digits.Count('.') <= 1;
    }

    /// <summary>Writes an approximate number.</summary>
    /// <param name="number">Number.</param>
    /// <param name="digits">Shortest digits.</param>
    /// <param name="type">Declared type, or null.</param>
    /// <returns>The SQL literal.</returns>
    private static string Real(double number, string digits, string? type)
    {
        Require.That(double.IsFinite(number), "SQL Server cannot store infinity or values that are not numbers.");
        if (type is not null && SqlServerTypes.Shape(type).Family is not TypeFamily.Real)
        {
            return digits;
        }

        var text = digits.Contains('E', StringComparison.Ordinal) ? digits : $"{digits}E0";
        return type is not null && SqlServerTypes.Same(type, "real") ? $"CAST({text} AS real)" : text;
    }

    /// <summary>Writes a time of day.</summary>
    /// <param name="value">Time.</param>
    /// <returns>The SQL literal.</returns>
    private static string Write(TimeOnly value) => $"CAST('{SqlLiteral.Text(value, TimePattern)}' AS time(7))";

    /// <summary>Writes a duration as a time of day, the only type in which SQL Server keeps one.</summary>
    /// <param name="value">Duration.</param>
    /// <returns>The SQL literal.</returns>
    private static string Write(TimeSpan value)
    {
        Require.That(value >= TimeSpan.Zero && value < TimeSpan.FromDays(1), "SQL Server can store only a time of day, less than 24 hours.");
        return Write(TimeOnly.FromTimeSpan(value));
    }

    /// <summary>Writes a date with a time in the type of the column, so that an index can be used.</summary>
    /// <param name="value">Value.</param>
    /// <param name="type">Declared type, or null.</param>
    /// <returns>The SQL literal.</returns>
    private static string Write(DateTime value, string? type) => (type is null ? string.Empty : SqlServerTypes.Standard(type).Name) switch
    {
        SqlServerTypes.DateTime => $"CAST('{SqlLiteral.Text(value, $"{TimestampPattern}.fff")}' AS datetime)",
        SqlServerTypes.SmallDateTime => $"CAST('{SqlLiteral.Text(value, TimestampPattern)}' AS smalldatetime)",
        "date" => $"CAST('{SqlLiteral.Text(value, DatePattern)}' AS date)",
        _ => $"CAST('{SqlLiteral.Text(value, $"{TimestampPattern}.fffffff")}' AS datetime2(7))",
    };
}
