// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Binds each CSV column to its conversion.</summary>
internal static partial class SqlFileCsv
{
    /// <summary>Binds column conversions once for a file.</summary>
    /// <param name="names">Column names.</param>
    /// <param name="types">Resolved column types.</param>
    /// <param name="declared">Converters of a complete declaration, if supplied.</param>
    /// <param name="options">Type overrides, layouts and null rules.</param>
    /// <returns>One conversion for each column.</returns>
    private static Field[] Fields(string[] names, string?[] types, SqlColumn[]? declared, SqlFileOptions options)
    {
        var forced = Forced(names, options);
        var fields = new Field[names.Length];
        for (var index = 0; index < fields.Length; index++)
        {
            var type = types[index]!;
            var layout = Layout(type, options);
            var column = declared?[index] ?? options.Types?.GetValueOrDefault(names[index]);
            if (type == DateType && layout is null)
            {
                column ??= new($"value {type}", [], []);
            }

            // Only a layout can infer a type that the default conversions do not know.
            fields[index] = new(type, layout is null ? column : column ?? new($"value {type}", [], []), layout, forced[index]);
        }

        return fields;
    }

    /// <summary>Selects the layout that applies to a column type.</summary>
    /// <param name="type">Resolved column type.</param>
    /// <param name="options">Configured layouts.</param>
    /// <returns>Layout, or null when the default conversion applies.</returns>
    private static SqlDateLayout? Layout(string type, SqlFileOptions options)
    {
        if (type.Equals(DateType, StringComparison.OrdinalIgnoreCase))
        {
            return options.DateFormat;
        }

        var isTimestamp = type.StartsWith(TimestampType, StringComparison.OrdinalIgnoreCase) || type.StartsWith("DATETIME", StringComparison.OrdinalIgnoreCase);
        return isTimestamp && !type.EndsWith(']') ? options.TimestampFormat : null;
    }

    /// <summary>Conversion of one column.</summary>
    /// <param name="Type">Resolved column type.</param>
    /// <param name="Column">Declared converter, or null for an inferred type.</param>
    /// <param name="Layout">Date or timestamp layout, if one applies.</param>
    /// <param name="Forced">Whether the null marker is text.</param>
    private sealed record Field(string Type, SqlColumn? Column, SqlDateLayout? Layout, bool Forced)
    {
        /// <summary>Converts one non-null field.</summary>
        /// <param name="text">Input text.</param>
        /// <returns>SQL value.</returns>
        /// <exception cref="FormatException">The field does not match its type or layout.</exception>
        internal object? Convert(string text)
        {
            if (Column is null)
            {
                return ConvertInferred(text, Type);
            }

            return Column.ConvertValue(Layout is null ? text : Layout.Read(text) ?? throw new FormatException("A CSV value does not match the configured date or timestamp format."));
        }
    }
}
