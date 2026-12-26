// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;

namespace ReactiveDB.Shell;

/// <summary>Writes shell results without reflection or runtime serialization metadata.</summary>
public static class ShellRenderer
{
    /// <summary>Aligned table mode.</summary>
    private const string Table = "table";

    /// <summary>Aligned column mode.</summary>
    private const string Column = "column";

    /// <summary>Executable statement mode.</summary>
    private const string Insert = "insert";

    /// <summary>Cell padding on both sides.</summary>
    private const int Padding = 2;

    /// <summary>Characters requiring CSV quoting.</summary>
    private static readonly SearchValues<char> CsvQuotes = SearchValues.Create(",\"\r\n");

    /// <summary>Writes rows using the selected output contract.</summary>
    /// <param name="writer">Result destination.</param>
    /// <param name="rows">Materialized query rows.</param>
    /// <param name="options">Formatting options.</param>
    /// <exception cref="ArgumentException">The output mode is unknown.</exception>
    public static void Render(TextWriter writer, IReadOnlyList<IReadOnlyDictionary<string, object?>> rows, ShellRenderOptions options)
    {
        switch (options.Mode)
        {
            case "trash":
            {
                return;
            }

            case "json" or "jsonlines":
            {
                WriteJson(writer, rows, options.Mode == "jsonlines", options.RowSeparator);
                return;
            }

            default:
            {
                RenderText(writer, rows, options);
                break;
            }
        }
    }

    /// <summary>Dispatches a validated text result.</summary>
    /// <param name="writer">Destination.</param>
    /// <param name="rows">Rows.</param>
    /// <param name="options">Formatting.</param>
    /// <exception cref="ArgumentException">The output mode is unknown.</exception>
    private static void RenderText(TextWriter writer, IReadOnlyList<IReadOnlyDictionary<string, object?>> rows, ShellRenderOptions options)
    {
        ValidateMode(options.Mode);
        if (rows.Count == 0)
        {
            return;
        }

        var columns = new List<string>(rows[0].Keys).ToArray();
        var count = DisplayCount(rows.Count, options);
        var values = TextRows(rows, columns, count, options.NullValue);
        if (options.Mode is "box" or Table or Column)
        {
            WriteAligned(writer, columns, values, options);
            return;
        }

        WriteTextRows(writer, rows, columns, values, options);
    }

    /// <summary>Validates a text mode.</summary>
    /// <param name="mode">Requested mode.</param>
    /// <exception cref="ArgumentException">The output mode is unknown.</exception>
    private static void ValidateMode(string mode)
    {
        string[] modes = ["box", Table, Column, "line", "list", "csv", "tabs", "markdown", "html", Insert];
        if (Array.IndexOf(modes, mode) < 0)
        {
            throw new ArgumentException("Unknown shell output mode.", nameof(mode));
        }
    }

    /// <summary>Applies display limits without truncating export formats.</summary>
    /// <param name="count">Available rows.</param>
    /// <param name="options">Formatting.</param>
    /// <returns>Rows to display.</returns>
    private static int DisplayCount(int count, ShellRenderOptions options)
    {
        string[] modes = ["box", Table, Column, "line", "list"];
        return Array.IndexOf(modes, options.Mode) >= 0 && options.MaxRows > 0 ? Math.Min(options.MaxRows, count) : count;
    }

    /// <summary>Formats text cells.</summary>
    /// <param name="rows">Rows.</param>
    /// <param name="columns">Column names.</param>
    /// <param name="count">Row count.</param>
    /// <param name="nullValue">Null marker.</param>
    /// <returns>Formatted cells.</returns>
    private static string[][] TextRows(IReadOnlyList<IReadOnlyDictionary<string, object?>> rows, string[] columns, int count, string nullValue)
    {
        var values = new string[count][];
        for (var row = 0; row < count; row++)
        {
            values[row] = new string[columns.Length];
            for (var column = 0; column < columns.Length; column++)
            {
                values[row][column] = Text(rows[row][columns[column]], nullValue);
            }
        }

        return values;
    }

    /// <summary>Writes unaligned formats.</summary>
    /// <param name="writer">Destination.</param>
    /// <param name="rows">Raw rows.</param>
    /// <param name="columns">Columns.</param>
    /// <param name="values">Formatted cells.</param>
    /// <param name="options">Formatting.</param>
    private static void WriteTextRows(TextWriter writer, IReadOnlyList<IReadOnlyDictionary<string, object?>> rows, string[] columns, string[][] values, ShellRenderOptions options)
    {
        var html = options.Mode == "html";
        if (html)
        {
            writer.Write($"<table>{options.RowSeparator}");
        }

        WriteHeaders(writer, columns, options);
        for (var index = 0; index < values.Length; index++)
        {
            switch (options.Mode)
            {
                case "line":
                {
                    for (var column = 0; column < columns.Length; column++)
                    {
                        writer.Write($"{columns[column]} = {values[index][column]}{options.RowSeparator}");
                    }

                    break;
                }

                case Insert:
                {
                    WriteInsert(writer, rows[index], columns, options);
                    break;
                }

                default:
                {
                    WriteRecord(writer, values[index], options);
                    break;
                }
            }
        }

        if (!html)
        {
            return;
        }

        writer.Write($"</table>{options.RowSeparator}");
    }

    /// <summary>Writes optional format headers.</summary>
    /// <param name="writer">Destination.</param>
    /// <param name="columns">Columns.</param>
    /// <param name="options">Formatting.</param>
    private static void WriteHeaders(TextWriter writer, string[] columns, ShellRenderOptions options)
    {
        if (!options.Headers || options.Mode is "line" or Insert)
        {
            return;
        }

        WriteRecord(writer, columns, options);
        if (options.Mode != "markdown")
        {
            return;
        }

        var separators = new string[columns.Length];
        Array.Fill(separators, "---");
        WriteRecord(writer, separators, options);
    }

    /// <summary>Writes an executable INSERT statement.</summary>
    /// <param name="writer">Destination.</param>
    /// <param name="row">Raw row.</param>
    /// <param name="columns">Columns.</param>
    /// <param name="options">Formatting.</param>
    private static void WriteInsert(TextWriter writer, IReadOnlyDictionary<string, object?> row, string[] columns, ShellRenderOptions options)
    {
        var names = new string[columns.Length];
        var values = new string[columns.Length];
        for (var index = 0; index < columns.Length; index++)
        {
            names[index] = QuoteIdentifier(columns[index]);
            values[index] = Literal(row[columns[index]]);
        }

        writer.Write($"INSERT INTO {QuoteIdentifier(options.InsertTable)} ({string.Join(", ", names)}) VALUES ({string.Join(", ", values)});{options.RowSeparator}");
    }

    /// <summary>Writes an escaped record.</summary>
    /// <param name="writer">Destination.</param>
    /// <param name="fields">Cells.</param>
    /// <param name="options">Formatting.</param>
    private static void WriteRecord(TextWriter writer, string[] fields, ShellRenderOptions options)
    {
        var mode = options.Mode;
        var separator = mode switch { "csv" => ",", "tabs" => "\t", "markdown" => " | ", "html" => string.Empty, _ => options.Separator };
        var encoded = new string[fields.Length];
        for (var index = 0; index < fields.Length; index++)
        {
            encoded[index] = EncodeCell(fields[index], mode);
        }

        var prefix = mode switch { "markdown" => "| ", "html" => "<tr>", _ => string.Empty };
        var suffix = mode switch { "markdown" => " |", "html" => "</tr>", _ => string.Empty };
        writer.Write($"{prefix}{string.Join(separator, encoded)}{suffix}{options.RowSeparator}");
    }

    /// <summary>Escapes a text cell.</summary>
    /// <param name="value">Cell.</param>
    /// <param name="mode">Format.</param>
    /// <returns>Escaped cell.</returns>
    private static string EncodeCell(string value, string mode) => mode switch
    {
        "csv" => value.AsSpan().ContainsAny(CsvQuotes) ? $"\"{value.Replace("\"", "\"\"", StringComparison.Ordinal)}\"" : value,
        "markdown" => value.Replace("|", "\\|", StringComparison.Ordinal).Replace("\r", "&#13;", StringComparison.Ordinal).Replace("\n", "<br>", StringComparison.Ordinal),
        "html" => $"<td>{WebUtility.HtmlEncode(value)}</td>",
        _ => value,
    };

    /// <summary>Computes cell widths.</summary>
    /// <param name="columns">Columns.</param>
    /// <param name="values">Cells.</param>
    /// <param name="options">Formatting.</param>
    /// <returns>Column widths.</returns>
    private static int[] Widths(string[] columns, string[][] values, ShellRenderOptions options)
    {
        var widths = new int[columns.Length];
        for (var index = 0; index < columns.Length; index++)
        {
            var width = columns[index].Length;
            foreach (var row in values)
            {
                width = Math.Max(width, row[index].Length);
            }

            widths[index] = index < options.Widths.Count && options.Widths[index] > 0 ? options.Widths[index] : width;
        }

        return widths;
    }

    /// <summary>Builds an aligned rule.</summary>
    /// <param name="widths">Widths.</param>
    /// <param name="options">Formatting.</param>
    /// <returns>Rule text.</returns>
    private static string Border(int[] widths, ShellRenderOptions options)
    {
        var parts = new string[widths.Length];
        var boxed = options.Mode != Column;
        var horizontal = options.Mode == "box" ? '\u2500' : '-';
        var cross = options.Mode == "box" ? "\u253c" : "+";
        for (var index = 0; index < widths.Length; index++)
        {
            parts[index] = new(horizontal, widths[index] + (boxed ? Padding : 0));
        }

        return boxed ? $"{cross}{string.Join(cross, parts)}{cross}" : string.Join("  ", parts);
    }

    /// <summary>Writes aligned text modes.</summary>
    /// <param name="writer">Destination.</param>
    /// <param name="columns">Columns.</param>
    /// <param name="values">Cells.</param>
    /// <param name="options">Formatting.</param>
    private static void WriteAligned(TextWriter writer, string[] columns, string[][] values, ShellRenderOptions options)
    {
        var widths = Widths(columns, values, options);
        var boxed = options.Mode != Column;
        var border = Border(widths, options);
        if (boxed)
        {
            writer.Write($"{border}{options.RowSeparator}");
        }

        if (options.Headers)
        {
            WriteAlignedLine(writer, columns, widths, options);
            writer.Write($"{border}{options.RowSeparator}");
        }

        foreach (var row in values)
        {
            WriteAlignedLine(writer, row, widths, options);
        }

        if (!boxed)
        {
            return;
        }

        writer.Write($"{border}{options.RowSeparator}");
    }

    /// <summary>Writes an aligned row.</summary>
    /// <param name="writer">Destination.</param>
    /// <param name="row">Cells.</param>
    /// <param name="widths">Widths.</param>
    /// <param name="options">Formatting.</param>
    private static void WriteAlignedLine(TextWriter writer, string[] row, int[] widths, ShellRenderOptions options)
    {
        var boxed = options.Mode != Column;
        var vertical = options.Mode == "box" ? "\u2502" : "|";
        var cells = new string[row.Length];
        for (var index = 0; index < row.Length; index++)
        {
            var value = row[index];
            cells[index] = (value.Length > widths[index] ? value[..widths[index]] : value).PadRight(widths[index]);
        }

        var prefix = boxed ? $"{vertical} " : string.Empty;
        var separator = boxed ? $" {vertical} " : "  ";
        var suffix = boxed ? $" {vertical}" : string.Empty;
        writer.Write($"{prefix}{string.Join(separator, cells)}{suffix}{options.RowSeparator}");
    }

    /// <summary>Formats a scalar using invariant culture.</summary>
    /// <param name="value">Scalar.</param>
    /// <param name="nullValue">Null marker.</param>
    /// <returns>Formatted scalar.</returns>
    private static string Text(object? value, string nullValue) => value switch
    {
        null => nullValue,
        byte[] bytes => Convert.ToHexString(bytes),
        DateTime date => date.ToString("O", CultureInfo.InvariantCulture),
        DateTimeOffset date => date.ToString("O", CultureInfo.InvariantCulture),
        IFormattable scalar => string.Create(CultureInfo.InvariantCulture, $"{scalar}"),
        _ => $"{value}",
    };

    /// <summary>Quotes a complete destination identifier.</summary>
    /// <param name="value">Identifier.</param>
    /// <returns>Quoted identifier.</returns>
    private static string QuoteIdentifier(string value) => $"\"{value.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";

    /// <summary>Formats an SQL literal.</summary>
    /// <param name="value">Scalar.</param>
    /// <returns>SQL literal.</returns>
    private static string Literal(object? value) => value switch
    {
        null => "NULL",
        bool boolean => boolean ? "TRUE" : "FALSE",
        byte[] bytes => $"X'{Convert.ToHexString(bytes)}'",
        _ => NumberOrString(value),
    };

    /// <summary>Formats numeric literals or quoted text.</summary>
    /// <param name="value">Scalar.</param>
    /// <returns>SQL literal.</returns>
    private static string NumberOrString(object value) => IsSmallInteger(value) || IsWideNumber(value)
        ? Text(value, string.Empty)
        : value switch
        {
            float number when float.IsFinite(number) => number.ToString("R", CultureInfo.InvariantCulture),
            double number when double.IsFinite(number) => number.ToString("R", CultureInfo.InvariantCulture),
            _ => $"'{Text(value, string.Empty).Replace("'", "''", StringComparison.Ordinal)}'",
        };

    /// <summary>Identifies narrow integer literals.</summary>
    /// <param name="value">Scalar.</param>
    /// <returns>Whether the value is a narrow integer.</returns>
    private static bool IsSmallInteger(object value) => value is byte or sbyte or short or ushort or int or uint;

    /// <summary>Identifies exact wide numeric literals.</summary>
    /// <param name="value">Scalar.</param>
    /// <returns>Whether the value has exact wide numeric syntax.</returns>
    private static bool IsWideNumber(object value) => value is long or ulong or Int128 or UInt128 or decimal;

    /// <summary>Writes an array or one object per record.</summary>
    /// <param name="writer">Destination.</param>
    /// <param name="rows">Rows.</param>
    /// <param name="lines">Whether to omit the array.</param>
    /// <param name="rowSeparator">Record terminator.</param>
    private static void WriteJson(TextWriter writer, IReadOnlyList<IReadOnlyDictionary<string, object?>> rows, bool lines, string rowSeparator)
    {
        if (!lines)
        {
            writer.Write('[');
        }

        for (var index = 0; index < rows.Count; index++)
        {
            if (!lines && index > 0)
            {
                writer.Write(',');
            }

            WriteJsonRow(writer, rows[index]);
            if (lines)
            {
                writer.Write(rowSeparator);
            }
        }

        if (lines)
        {
            return;
        }

        writer.Write(']');
        writer.Write(rowSeparator);
    }

    /// <summary>Writes a single JSON object.</summary>
    /// <param name="writer">Destination.</param>
    /// <param name="row">Row.</param>
    private static void WriteJsonRow(TextWriter writer, IReadOnlyDictionary<string, object?> row)
    {
        using var stream = new MemoryStream();
        using (var json = new Utf8JsonWriter(stream))
        {
            json.WriteStartObject();
            foreach (var pair in row)
            {
                json.WritePropertyName(pair.Key);
                WriteJsonValue(json, pair.Value);
            }

            json.WriteEndObject();
        }

        writer.Write(Encoding.UTF8.GetString(stream.ToArray()));
    }

    /// <summary>Writes a JSON scalar with lossless wide integers and named nonfinite values.</summary>
    /// <param name="writer">JSON destination.</param>
    /// <param name="value">Scalar.</param>
    private static void WriteJsonValue(Utf8JsonWriter writer, object? value)
    {
        switch (value)
        {
            case null:
            {
                writer.WriteNullValue();
                break;
            }

            case bool boolean:
            {
                writer.WriteBooleanValue(boolean);
                break;
            }

            case byte or sbyte or short or ushort or int or uint:
            {
                writer.WriteNumberValue(Convert.ToDecimal(value, CultureInfo.InvariantCulture));
                break;
            }

            case decimal number:
            {
                writer.WriteNumberValue(number);
                break;
            }

            case float number when float.IsFinite(number):
            {
                writer.WriteNumberValue(number);
                break;
            }

            case double number when double.IsFinite(number):
            {
                writer.WriteNumberValue(number);
                break;
            }

            case byte[] bytes:
            {
                writer.WriteBase64StringValue(bytes);
                break;
            }

            default:
            {
                writer.WriteStringValue(Text(value, string.Empty));
                break;
            }
        }
    }
}
