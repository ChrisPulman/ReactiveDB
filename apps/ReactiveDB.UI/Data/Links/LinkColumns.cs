// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace ReactiveDB.UI.Data.Links;

/// <summary>Sends the column types of a query beside its description, and restores values from the text of an answer.</summary>
internal static class LinkColumns
{
    /// <summary>Writes the names and types as one JSON object.</summary>
    /// <param name="columns">Columns.</param>
    /// <returns>JSON text, or null when the columns are not known.</returns>
    internal static string? Write(IReadOnlyList<SharedColumn> columns)
    {
        if (columns.Count == 0)
        {
            return null;
        }

        var output = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(output))
        {
            writer.WriteStartObject();
            foreach (var column in columns)
            {
                writer.WriteString(column.Name, column.Type);
            }

            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(output.WrittenSpan);
    }

    /// <summary>Reads the names and types that another computer sent.</summary>
    /// <param name="text">JSON text, or null.</param>
    /// <returns>Columns, empty when the text is missing or not readable.</returns>
    internal static SharedColumn[] Read(string? text)
    {
        if (text is null)
        {
            return [];
        }

        try
        {
            using var document = JsonDocument.Parse(text);
            var columns = new List<SharedColumn>();
            foreach (var property in document.RootElement.EnumerateObject())
            {
                columns.Add(new(property.Name, property.Value.GetString() ?? string.Empty));
            }

            return [.. columns];
        }
        catch (Exception error) when (error is JsonException or InvalidOperationException)
        {
            // Types only improve the display, so an unusual server still works without them.
            return [];
        }
    }

    /// <summary>Names the type of a value for a column without a declared type, such as a calculated column of a view.</summary>
    /// <param name="value">Value of the database.</param>
    /// <returns>A type whose values JSON does not tell from others, or an empty string.</returns>
    internal static string TypeOf(object? value) => value switch
    {
        DateOnly => "DATE",
        TimeOnly => "TIME",
        DateTime => "TIMESTAMP",
        DateTimeOffset => "TIMESTAMPTZ",
        Guid => "UUID",
        Int128 => "HUGEINT",
        byte[] => "BLOB",
        double => "DOUBLE",
        float => "FLOAT",
        decimal => "DECIMAL",
        _ => string.Empty,
    };

    /// <summary>Restores a value from its text, or from a number that JSON writes in the same way for every type.</summary>
    /// <param name="value">Value of the answer.</param>
    /// <param name="type">SQL type of the column, or null when it is not known.</param>
    /// <returns>The value in its own type, or the unchanged value when it does not match the type.</returns>
    internal static object? Restore(object? value, string? type)
    {
        if (value is null || type is null)
        {
            return value;
        }

        var end = type.IndexOf('(', StringComparison.Ordinal);
        var name = (end < 0 ? type : type[..end]).ToUpperInvariant();
        return value is string text ? Parse(text, name) : Number(value, name);
    }

    /// <summary>Restores a value from its text.</summary>
    /// <param name="text">Text of the answer.</param>
    /// <param name="type">SQL type in capitals.</param>
    /// <returns>The value in its own type, or the text when it does not match the type.</returns>
    private static object Parse(string text, string type) => type switch
    {
        "DATE" when DateOnly.TryParse(text, CultureInfo.InvariantCulture, out var date) => date,
        "TIME" when TimeOnly.TryParse(text, CultureInfo.InvariantCulture, out var time) => time,
        "DATE" or "TIMESTAMP" when DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var moment) => moment,
        "TIMESTAMPTZ" or "TIMESTAMP WITH TIME ZONE" when DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var moment) => moment,
        "UUID" when Guid.TryParse(text, out var identifier) => identifier,
        "HUGEINT" when Int128.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var number) => number,
        "BLOB" when Bytes(text) is { } bytes => bytes,
        _ => text,
    };

    /// <summary>Restores the type of a number. A whole price would otherwise arrive as an integer.</summary>
    /// <param name="value">Number of the answer. Other values stay as they are.</param>
    /// <param name="type">SQL type in capitals.</param>
    /// <returns>The number in the type of its column.</returns>
    private static object Number(object value, string type) => type switch
    {
        _ when value is not (long or decimal or double) => value,
        "DOUBLE" or "DOUBLE PRECISION" => Convert.ToDouble(value, CultureInfo.InvariantCulture),
        "FLOAT" or "REAL" => Convert.ToSingle(value, CultureInfo.InvariantCulture),
        "DECIMAL" or "NUMERIC" when value is long => Convert.ToDecimal(value, CultureInfo.InvariantCulture),
        _ => value,
    };

    /// <summary>Decodes a binary value.</summary>
    /// <param name="text">Base64 text.</param>
    /// <returns>The bytes, or null when the text has another form.</returns>
    private static byte[]? Bytes(string text)
    {
        var buffer = new byte[text.Length];
        return Convert.TryFromBase64String(text, buffer, out var count) ? buffer[..count] : null;
    }
}
