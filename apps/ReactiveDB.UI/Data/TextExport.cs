// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Collections;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using ReactiveDB.UI.Data.Transfer;

namespace ReactiveDB.UI.Data;

/// <summary>Writes rows as delimited text and JSON.</summary>
internal static class TextExport
{
    /// <summary>Bytes buffered before the JSON writer flushes.</summary>
    private const int FlushBytes = 32 * 1024;

    /// <summary>Encoding of text files.</summary>
    private static readonly UTF8Encoding Utf8 = new(false);

    /// <summary>Writes only the escapes that JSON needs.</summary>
    private static readonly JsonWriterOptions Compact = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>Writes delimited text.</summary>
    /// <param name="tables">One table.</param>
    /// <param name="options">Options of the file.</param>
    /// <param name="stream">Destination.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>No remark.</returns>
    internal static async Task<string?> CsvAsync(IReadOnlyList<TransferRows> tables, ExportOptions options, Stream stream, CancellationToken cancellationToken)
    {
        var writer = new StreamWriter(stream, Utf8, FlushBytes, true);
        await using var closing = writer.ConfigureAwait(false);
        var format = new CsvOptions(options.Delimiter, '"', options.NullText);
        _ = await Csv.WriteAsync(FieldsAsync(tables[0], options, cancellationToken), writer, format, cancellationToken).ConfigureAwait(false);
        return null;
    }

    /// <summary>Writes one JSON array.</summary>
    /// <param name="tables">One table.</param>
    /// <param name="options">Options of the file.</param>
    /// <param name="stream">Destination.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>No remark.</returns>
    internal static async Task<string?> JsonAsync(IReadOnlyList<TransferRows> tables, ExportOptions options, Stream stream, CancellationToken cancellationToken)
    {
        var writer = new Utf8JsonWriter(stream, Compact with { Indented = options.IsIndented });
        await using var closing = writer.ConfigureAwait(false);
        var names = tables[0].Names;
        writer.WriteStartArray();
        await foreach (var row in tables[0].ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            WriteRow(writer, names, row);
            if (writer.BytesPending >= FlushBytes)
            {
                await writer.FlushAsync(cancellationToken).ConfigureAwait(false);
            }
        }

        writer.WriteEndArray();
        await writer.FlushAsync(cancellationToken).ConfigureAwait(false);
        return null;
    }

    /// <summary>Writes one JSON object on each line.</summary>
    /// <param name="tables">One table.</param>
    /// <param name="options">Options of the file, none of which apply.</param>
    /// <param name="stream">Destination.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>No remark.</returns>
    internal static async Task<string?> JsonLinesAsync(IReadOnlyList<TransferRows> tables, ExportOptions options, Stream stream, CancellationToken cancellationToken)
    {
        _ = options;
        var buffer = new ArrayBufferWriter<byte>();
        var writer = new Utf8JsonWriter(buffer, Compact);
        await using var closing = writer.ConfigureAwait(false);
        var names = tables[0].Names;
        await foreach (var row in tables[0].ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            writer.Reset();
            WriteRow(writer, names, row);
            await writer.FlushAsync(cancellationToken).ConfigureAwait(false);
            buffer.GetSpan(1)[0] = (byte)'\n';
            buffer.Advance(1);
            if (buffer.WrittenCount < FlushBytes)
            {
                continue;
            }

            await stream.WriteAsync(buffer.WrittenMemory, cancellationToken).ConfigureAwait(false);
            buffer.ResetWrittenCount();
        }

        await stream.WriteAsync(buffer.WrittenMemory, cancellationToken).ConfigureAwait(false);
        return null;
    }

    /// <summary>Writes one object.</summary>
    /// <param name="writer">JSON writer.</param>
    /// <param name="names">Column names.</param>
    /// <param name="row">Column values.</param>
    internal static void WriteRow(Utf8JsonWriter writer, string[] names, object?[] row)
    {
        writer.WriteStartObject();
        for (var index = 0; index < row.Length; index++)
        {
            writer.WritePropertyName(names[index]);
            WriteValue(writer, row[index]);
        }

        writer.WriteEndObject();
    }

    /// <summary>Formats fields. The first line names the columns when this is wanted.</summary>
    /// <param name="rows">Rows.</param>
    /// <param name="options">Options of the file.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>Fields.</returns>
    private static async IAsyncEnumerable<string?[]> FieldsAsync(TransferRows rows, ExportOptions options, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        if (options.HasHeader && rows.Columns.Count != 0)
        {
            yield return rows.Names;
        }

        var cells = new TextCells(options);
        await foreach (var row in rows.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            var fields = new string?[row.Length];
            for (var index = 0; index < fields.Length; index++)
            {
                fields[index] = row[index] is { } value ? cells.Format(value) : null;
            }

            yield return fields;
        }
    }

    /// <summary>Writes one value, preserving JSON types.</summary>
    /// <param name="writer">Destination.</param>
    /// <param name="value">Stored value.</param>
    private static void WriteValue(Utf8JsonWriter writer, object? value)
    {
        switch (RowShape.Normalize(value))
        {
            case null:
            {
                writer.WriteNullValue();
                break;
            }

            case bool flag:
            {
                writer.WriteBooleanValue(flag);
                break;
            }

            case string text:
            {
                writer.WriteStringValue(text);
                break;
            }

            case byte[] bytes:
            {
                writer.WriteStringValue(TextCells.Plain(bytes));
                break;
            }

            case IEnumerable<KeyValuePair<string, object?>> map:
            {
                WriteMap(writer, map);
                break;
            }

            case IEnumerable<KeyValuePair<object, object?>> map:
            {
                WriteMap(writer, map);
                break;
            }

            case IEnumerable list:
            {
                writer.WriteStartArray();
                foreach (var item in list)
                {
                    WriteValue(writer, item);
                }

                writer.WriteEndArray();
                break;
            }

            case var scalar:
            {
                WriteScalar(writer, scalar);
                break;
            }
        }
    }

    /// <summary>Writes nested fields.</summary>
    /// <typeparam name="TKey">Key type.</typeparam>
    /// <param name="writer">Destination.</param>
    /// <param name="map">Fields.</param>
    private static void WriteMap<TKey>(Utf8JsonWriter writer, IEnumerable<KeyValuePair<TKey, object?>> map)
    {
        writer.WriteStartObject();
        foreach (var (name, item) in map)
        {
            writer.WritePropertyName(CellText.Format(name));
            WriteValue(writer, item);
        }

        writer.WriteEndObject();
    }

    /// <summary>Writes finite numbers without quotes and other scalars as text.</summary>
    /// <param name="writer">Destination.</param>
    /// <param name="value">Scalar.</param>
    private static void WriteScalar(Utf8JsonWriter writer, object value)
    {
        var text = TextCells.Plain(value);
        if (CellText.IsNumeric(value) && char.IsAsciiDigit(text[^1]) && !text.Contains('/', StringComparison.Ordinal))
        {
            writer.WriteRawValue(text);
        }
        else
        {
            writer.WriteStringValue(text);
        }
    }
}
