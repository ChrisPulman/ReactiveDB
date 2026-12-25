// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using System.Text.Json;
using ReactiveDB.UI.Data;

namespace ReactiveDB.UI.Views;

/// <summary>Formats cells for the clipboard while it reads them once from first to last.</summary>
/// <param name="request">Cells to copy.</param>
internal sealed class GridCopy(CopyRequest request)
{
    /// <summary>Most cells copied at once.</summary>
    internal const long MaximumCells = 1_000_000;

    /// <summary>Most characters copied at once. Larger clipboard contents stop other applications.</summary>
    private const int MaximumLength = 64 * 1024 * 1024;

    /// <summary>Rows in one INSERT statement, which every source accepts.</summary>
    private const int InsertRows = 500;

    /// <summary>Text between columns of a spreadsheet.</summary>
    private const char Tab = '\t';

    /// <summary>Characters that make a spreadsheet expect quotes.</summary>
    private const string Quoted = "\t\r\n";

    /// <summary>JSON text without needless escapes and with aligned rows.</summary>
    private static readonly JsonWriterOptions JsonOptions = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>Formatted text.</summary>
    private readonly StringBuilder _text = new();

    /// <summary>Names of the copied columns.</summary>
    private readonly string[] _names = Array.ConvertAll(request.Columns, column => request.Source.Columns.Current[column]);

    /// <summary>Formats the cells.</summary>
    /// <param name="request">Cells to copy.</param>
    /// <param name="cancellationToken">Stops reading.</param>
    /// <returns>The text.</returns>
    /// <exception cref="InvalidOperationException">The text would be too long for a clipboard.</exception>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static Task<string> FormatAsync(CopyRequest request, CancellationToken cancellationToken) => new GridCopy(request).FormatAsync(cancellationToken);

    /// <summary>Quotes text that contains separators, as spreadsheets do.</summary>
    /// <param name="text">Cell text.</param>
    /// <returns>Text for one cell.</returns>
    private static string Spreadsheet(string text) => text.AsSpan().ContainsAny(Quoted) ? SqlName.Quote(text, '"', '"') : text;

    /// <summary>Escapes text for a Markdown table.</summary>
    /// <param name="text">Cell text.</param>
    /// <returns>Text for one cell.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Markdown(string text) => text
        .Replace("\\", @"\\", StringComparison.Ordinal)
        .Replace("|", "\\|", StringComparison.Ordinal)
        .ReplaceLineEndings("<br>");

    /// <summary>Formats a value without knowledge of the source.</summary>
    /// <param name="value">Stored value.</param>
    /// <returns>A standard SQL literal.</returns>
    private static string Standard(object? value) => value switch
    {
        null => "NULL",
        bool flag => flag ? "TRUE" : "FALSE",
        byte[] bytes => $"X'{Convert.ToHexString(bytes)}'",
        _ when CellText.IsNumeric(value) && CellText.Format(value) is var number && char.IsAsciiDigit(number[^1]) => number,
        _ => SqlName.Literal(CellText.Format(value)),
    };

    /// <summary>Reads and formats every row.</summary>
    /// <param name="cancellationToken">Stops reading.</param>
    /// <returns>The text.</returns>
    /// <exception cref="InvalidOperationException">The text would be too long for a clipboard.</exception>
    private async Task<string> FormatAsync(CancellationToken cancellationToken)
    {
        Begin();
        var index = 0;
        var values = new object?[request.Columns.Length];
        await foreach (var row in request.Source.ScanAsync(request.Top, request.Bottom + 1, cancellationToken).ConfigureAwait(false))
        {
            for (var position = 0; position < values.Length; position++)
            {
                values[position] = request.Columns[position] is var column && column < row.Length ? row[column] : null;
            }

            Append(index, values);
            index++;
            if (_text.Length > MaximumLength)
            {
                throw new InvalidOperationException("The selection is too large for the clipboard. Export the result instead.");
            }
        }

        End(index);
        return _text.ToString();
    }

    /// <summary>Writes the text before the first row.</summary>
    private void Begin()
    {
        if (request.Style is CopyStyle.Headers)
        {
            _ = _text.AppendJoin(Tab, Array.ConvertAll(_names, Spreadsheet)).AppendLine();
        }
        else if (request.Style is CopyStyle.Markdown)
        {
            _ = _text.Append("| ").AppendJoin(" | ", Array.ConvertAll(_names, Markdown)).AppendLine(" |")
                .Append('|').AppendJoin('|', Array.ConvertAll(_names, static _ => " --- ")).AppendLine("|");
        }
    }

    /// <summary>Writes one row.</summary>
    /// <param name="index">Zero-based number of the row in the copy.</param>
    /// <param name="values">Copied values.</param>
    private void Append(int index, object?[] values)
    {
        switch (request.Style)
        {
            case CopyStyle.Insert:
            {
                AppendInsert(index, values);
                break;
            }

            case CopyStyle.Json:
            {
                AppendJson(index, values);
                break;
            }

            case CopyStyle.Markdown:
            {
                _ = _text.Append("| ").AppendJoin(" | ", Array.ConvertAll(values, static value => Markdown(CellText.Format(value)))).AppendLine(" |");
                break;
            }

            default:
            {
                AppendPlain(index, values);
                break;
            }
        }
    }

    /// <summary>Writes tab-separated values. One value alone is copied without quotes.</summary>
    /// <param name="index">Zero-based number of the row in the copy.</param>
    /// <param name="values">Copied values.</param>
    private void AppendPlain(int index, object?[] values)
    {
        if (request.Cells == 1)
        {
            _ = _text.Append(CellText.Format(values[0]));
            return;
        }

        if (index != 0)
        {
            _ = _text.AppendLine();
        }

        for (var position = 0; position < values.Length; position++)
        {
            _ = _text.Append(position == 0 ? string.Empty : "\t").Append(Spreadsheet(CellText.Format(values[position])));
        }
    }

    /// <summary>Writes the values of an INSERT statement.</summary>
    /// <param name="index">Zero-based number of the row in the copy.</param>
    /// <param name="values">Copied values.</param>
    private void AppendInsert(int index, object?[] values)
    {
        if (index % InsertRows == 0)
        {
            _ = _text.Append(index == 0 ? string.Empty : $";{Environment.NewLine}").Append(CultureInfo.InvariantCulture, $"INSERT INTO {request.Table} (")
                .AppendJoin(", ", Array.ConvertAll(_names, Declared)).AppendLine(") VALUES");
        }
        else
        {
            _ = _text.AppendLine(",");
        }

        _ = _text.Append("  (").AppendJoin(", ", Array.ConvertAll(values, value => request.Dialect?.Literal(value) ?? Standard(value))).Append(')');
    }

    /// <summary>Formats a column name for an INSERT statement.</summary>
    /// <param name="name">Column name, which can be the text of an expression.</param>
    /// <returns>The SQL name.</returns>
    private string Declared(string name)
    {
        try
        {
            return request.Dialect?.Declared(name) ?? (SqlName.IsSimple(name) ? name : SqlName.Quote(name, '"', '"'));
        }
        catch (ArgumentException)
        {
            // The source cannot store this name, so the person who pastes the statement has a valid one to change.
            return SqlName.Simple(name, "column_name");
        }
    }

    /// <summary>Writes one JSON object.</summary>
    /// <param name="index">Zero-based number of the row in the copy.</param>
    /// <param name="values">Copied values.</param>
    private void AppendJson(int index, object?[] values)
    {
        var buffer = new System.Buffers.ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer, JsonOptions))
        {
            TextExport.WriteRow(writer, _names, values);
        }

        _ = _text.AppendLine(index == 0 ? "[" : ",").Append("  ").Append(Encoding.UTF8.GetString(buffer.WrittenSpan));
    }

    /// <summary>Writes the text after the last row.</summary>
    /// <param name="count">Number of rows.</param>
    private void End(int count) => _ = request.Style switch
    {
        CopyStyle.Json => _text.AppendLine(count == 0 ? "[" : string.Empty).Append(']'),
        CopyStyle.Insert when count > 0 => _text.Append(';'),
        _ => _text,
    };
}
