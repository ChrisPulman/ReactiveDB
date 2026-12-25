// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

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
    internal static string Format(object? value, string? type) => SqlLiteral.Write(Values, value, type);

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
        var prefix = SqlServerTypes.IsNarrow(type) && System.Text.Ascii.IsValid(text) ? string.Empty : "N";

        // SQL Server removes a backslash together with the line break after it, unless they are in different literals.
        return prefix + SqlName.Literal(text)
            .Replace("\\\r\n", $"\\' + {prefix}'\r\n", StringComparison.Ordinal)
            .Replace("\\\n", $"\\' + {prefix}'\n", StringComparison.Ordinal);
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
