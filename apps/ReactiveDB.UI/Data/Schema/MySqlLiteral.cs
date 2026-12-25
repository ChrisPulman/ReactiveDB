// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;

namespace ReactiveDB.UI.Data.Schema;

/// <summary>Writes values for MySQL and MariaDB.</summary>
internal static class MySqlLiteral
{
    /// <summary>Date without a time.</summary>
    private const string DatePattern = "yyyy-MM-dd";

    /// <summary>Time of day.</summary>
    private const string TimePattern = "HH:mm:ss.FFFFFF";

    /// <summary>Value syntax.</summary>
    private static readonly LiteralSyntax Values = new(
        static (text, _) => Text(text),
        static (value, _) => value ? "TRUE" : "FALSE",
        static (digits, _) => $"X'{digits}'",
        static (digits, _) => digits,
        Real)
    {
        Date = static (value, _) => $"DATE '{SqlLiteral.Text(value, DatePattern)}'",
        Time = static (value, _) => $"TIME '{SqlLiteral.Text(value, TimePattern)}'",
        Timestamp = Write,
        Instant = static (value, type) => Write(value.UtcDateTime, type),
        Duration = static (value, _) => Write(value),
        Identifier = static (value, _) => $"'{value}'",
    };

    /// <summary>Writes a value.</summary>
    /// <param name="value">CLR value, or null.</param>
    /// <param name="type">Declared column type, or null.</param>
    /// <returns>The SQL literal.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string Format(object? value, string? type) => SqlLiteral.Write(Values, value, type);

    /// <summary>Writes a description. The server accepts only plain text there, so a backslash is written the way its default mode reads it.</summary>
    /// <param name="text">Description.</param>
    /// <returns>The literal.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string Comment(string text) => SqlName.Literal(text.Replace(@"\", @"\\", StringComparison.Ordinal));

    /// <summary>Writes text. The meaning of a backslash depends on the server mode, so text with one is written as its bytes.</summary>
    /// <param name="text">Text.</param>
    /// <returns>The SQL literal.</returns>
    private static string Text(string text) =>
        text.AsSpan().ContainsAny('\\', '\0') ? $"_utf8mb4 X'{Convert.ToHexString(Encoding.UTF8.GetBytes(text))}'" : SqlName.Literal(text);

    /// <summary>Writes an approximate number.</summary>
    /// <param name="number">Number.</param>
    /// <param name="digits">Shortest digits.</param>
    /// <param name="type">Declared type, or null.</param>
    /// <returns>The SQL literal.</returns>
    private static string Real(double number, string digits, string? type)
    {
        Require.That(double.IsFinite(number), "MySQL cannot store infinity or values that are not numbers.");
        var shape = type is null ? new(TypeFamily.Real) : MySqlTypes.Shape(type);
        if (shape.Family is not TypeFamily.Real)
        {
            return digits;
        }

        var text = digits.Contains('E', StringComparison.Ordinal) ? digits : $"{digits}E0";
        return shape == MySqlTypes.Shape("float") ? $"CAST({text} AS FLOAT)" : text;
    }

    /// <summary>Writes a date with a time.</summary>
    /// <param name="value">Value.</param>
    /// <param name="type">Declared type, or null.</param>
    /// <returns>The SQL literal.</returns>
    private static string Write(DateTime value, string? type) => type is not null && MySqlTypes.Shape(type).Family is TypeFamily.Date
        ? $"DATE '{SqlLiteral.Text(value, DatePattern)}'"
        : $"TIMESTAMP '{SqlLiteral.Text(value, $"{DatePattern} {TimePattern}")}'";

    /// <summary>Writes a duration, which can be longer than a day.</summary>
    /// <param name="value">Duration.</param>
    /// <returns>The SQL literal.</returns>
    private static string Write(TimeSpan value)
    {
        var length = value.Duration();
        return string.Create(CultureInfo.InvariantCulture, $"TIME '{(value < TimeSpan.Zero ? "-" : string.Empty)}{(long)length.TotalHours:00}:{length:mm\\:ss\\.ffffff}'");
    }
}
