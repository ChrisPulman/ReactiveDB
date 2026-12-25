// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;

namespace ReactiveDB.UI.Data;

/// <summary>Writes results as text without inferring a schema.</summary>
internal static class TextExport
{
    /// <summary>Bytes buffered before the JSON writer flushes.</summary>
    private const int FlushBytes = 32 * 1024;

    /// <summary>Writes CSV with a header.</summary>
    /// <param name="rows">Results.</param>
    /// <param name="stream">Destination.</param>
    /// <param name="cancellationToken">Stops writing.</param>
    /// <returns>Completion of writing.</returns>
    internal static async Task CsvAsync(ResultSet rows, Stream stream, CancellationToken cancellationToken)
    {
        await using var writer = new StreamWriter(stream, new UTF8Encoding(false), -1, true);
        _ = await Csv.WriteAsync(CsvRowsAsync(rows, cancellationToken), writer, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Writes one JSON array.</summary>
    /// <param name="rows">Results.</param>
    /// <param name="stream">Destination.</param>
    /// <param name="cancellationToken">Stops writing.</param>
    /// <returns>Completion of writing.</returns>
    internal static async Task JsonAsync(ResultSet rows, Stream stream, CancellationToken cancellationToken)
    {
        await using var writer = new Utf8JsonWriter(stream, new() { Indented = true });
        writer.WriteStartArray();
        await foreach (var row in rows.Rows.ConfigureAwait(false))
        {
            WriteRow(writer, rows.Columns.Current, row);
            if (writer.BytesPending >= FlushBytes)
            {
                await writer.FlushAsync(cancellationToken).ConfigureAwait(false);
            }
        }

        writer.WriteEndArray();
        await writer.FlushAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Writes one JSON object on each line.</summary>
    /// <param name="rows">Results.</param>
    /// <param name="stream">Destination.</param>
    /// <param name="cancellationToken">Stops writing.</param>
    /// <returns>Completion of writing.</returns>
    internal static async Task JsonLinesAsync(ResultSet rows, Stream stream, CancellationToken cancellationToken)
    {
        var buffer = new System.Buffers.ArrayBufferWriter<byte>();
        await using var writer = new Utf8JsonWriter(buffer);
        await foreach (var row in rows.Rows.ConfigureAwait(false))
        {
            writer.Reset();
            WriteRow(writer, rows.Columns.Current, row);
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
    }

    /// <summary>Formats CSV fields. The first row names the columns.</summary>
    /// <param name="rows">Results.</param>
    /// <param name="cancellationToken">Stops enumeration.</param>
    /// <returns>Text fields.</returns>
    /// <exception cref="FormatException">A later row introduces another column.</exception>
    private static async IAsyncEnumerable<string?[]> CsvRowsAsync(ResultSet rows, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        string[]? header = null;
        await foreach (var row in rows.Rows.WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            if (header is null)
            {
                header = rows.Columns.Current;
                yield return header;
            }

            if (row.Length > header.Length)
            {
                throw new FormatException("A later row introduces another column. Select the columns by name, or export JSON.");
            }

            var fields = new string?[header.Length];
            for (var index = 0; index < row.Length; index++)
            {
                fields[index] = row[index] is null ? null : CellText.Format(row[index]);
            }

            yield return fields;
        }

        if (header is null && rows.Columns.Current is { Length: > 0 } names)
        {
            yield return names;
        }
    }

    /// <summary>Writes one object.</summary>
    /// <param name="writer">Destination.</param>
    /// <param name="names">Column names.</param>
    /// <param name="row">Values.</param>
    private static void WriteRow(Utf8JsonWriter writer, string[] names, object?[] row)
    {
        writer.WriteStartObject();
        for (var index = 0; index < row.Length; index++)
        {
            writer.WritePropertyName(names[index]);
            WriteValue(writer, row[index]);
        }

        writer.WriteEndObject();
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
                writer.WriteBase64StringValue(bytes);
                break;
            }

            case IEnumerable<KeyValuePair<string, object?>> map:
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
    /// <param name="writer">Destination.</param>
    /// <param name="map">Fields.</param>
    private static void WriteMap(Utf8JsonWriter writer, IEnumerable<KeyValuePair<string, object?>> map)
    {
        writer.WriteStartObject();
        foreach (var (name, item) in map)
        {
            writer.WritePropertyName(name);
            WriteValue(writer, item);
        }

        writer.WriteEndObject();
    }

    /// <summary>Writes finite numbers without quotes and other scalars as text.</summary>
    /// <param name="writer">Destination.</param>
    /// <param name="value">Scalar.</param>
    private static void WriteScalar(Utf8JsonWriter writer, object value)
    {
        var text = CellText.Format(value);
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
