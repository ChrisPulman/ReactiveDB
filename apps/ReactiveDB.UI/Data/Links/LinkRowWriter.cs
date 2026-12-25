// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Collections;
using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;

namespace ReactiveDB.UI.Data.Links;

/// <summary>
/// Writes rows as the JSON of a database link. Every SQL type can be sent: values that JSON does not know become text, nested values become
/// JSON text, and binary values become base64.
/// </summary>
internal sealed class LinkRowWriter : IAsyncDisposable
{
    /// <summary>Writes letters of every alphabet as they are. The usual setting needs six bytes for each of them.</summary>
    private static readonly JsonWriterOptions Options = new() { Encoder = JavaScriptEncoder.Create(UnicodeRanges.All) };

    /// <summary>Bytes of the answer.</summary>
    private readonly ArrayBufferWriter<byte> _output = new();

    /// <summary>Writer of the answer.</summary>
    private readonly Utf8JsonWriter _writer;

    /// <summary>Initializes a new instance of the <see cref="LinkRowWriter"/> class.</summary>
    internal LinkRowWriter()
    {
        _writer = new(_output, Options);
        _writer.WriteStartArray();
    }

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask DisposeAsync() => _writer.DisposeAsync();

    /// <summary>Adds one row.</summary>
    /// <param name="names">Column names.</param>
    /// <param name="values">Values, which can be fewer than the names.</param>
    /// <exception cref="InvalidDataException">The answer does not fit into one message.</exception>
    internal void Add(string[] names, object?[] values)
    {
        _writer.WriteStartObject();
        for (var index = 0; index < values.Length; index++)
        {
            _writer.WritePropertyName(names[index]);
            Write(_writer, RowShape.Normalize(values[index]));
            CheckSize(_writer.BytesCommitted + _writer.BytesPending);
        }

        _writer.WriteEndObject();
    }

    /// <summary>Ends the answer.</summary>
    /// <returns>The JSON text.</returns>
    internal ReadOnlyMemory<byte> Complete()
    {
        _writer.WriteEndArray();
        _writer.Flush();
        CheckSize(_output.WrittenCount);
        return _output.WrittenMemory;
    }

    /// <summary>Writes one value.</summary>
    /// <param name="writer">Destination.</param>
    /// <param name="value">SQL value.</param>
    private static void Write(Utf8JsonWriter writer, object? value)
    {
        switch (value)
        {
            case null:
            {
                writer.WriteNullValue();
                break;
            }

            case string text:
            {
                CheckSize(text.Length);
                writer.WriteStringValue(text);
                break;
            }

            case byte[] bytes:
            {
                CheckSize(bytes.Length);
                writer.WriteBase64StringValue(bytes);
                break;
            }

            case bool flag:
            {
                writer.WriteBooleanValue(flag);
                break;
            }

            case IEnumerable:
            {
                WriteNested(writer, value);
                break;
            }

            default:
            {
                WriteScalar(writer, value);
                break;
            }
        }
    }

    /// <summary>Writes a number, date or other simple value.</summary>
    /// <param name="writer">Destination.</param>
    /// <param name="value">SQL value.</param>
    private static void WriteScalar(Utf8JsonWriter writer, object value)
    {
        switch (value)
        {
            case DateTime time:
            {
                writer.WriteStringValue(time);
                break;
            }

            case DateTimeOffset time:
            {
                writer.WriteStringValue(time);
                break;
            }

            case float or double:
            {
                WriteFloat(writer, Convert.ToDouble(value, CultureInfo.InvariantCulture));
                break;
            }

            case IConvertible when CellText.IsNumeric(value):
            {
                writer.WriteNumberValue(Convert.ToDecimal(value, CultureInfo.InvariantCulture));
                break;
            }

            default:
            {
                writer.WriteStringValue(CellText.Format(value));
                break;
            }
        }
    }

    /// <summary>Writes a floating-point number. JSON has no infinity, so such values are left out.</summary>
    /// <param name="writer">Destination.</param>
    /// <param name="number">Number.</param>
    private static void WriteFloat(Utf8JsonWriter writer, double number)
    {
        if (double.IsFinite(number))
        {
            writer.WriteNumberValue(number);
        }
        else
        {
            writer.WriteNullValue();
        }
    }

    /// <summary>Writes a list, structure or map as JSON text, because an answer contains only simple values.</summary>
    /// <param name="writer">Destination.</param>
    /// <param name="value">Nested value.</param>
    private static void WriteNested(Utf8JsonWriter writer, object value)
    {
        var text = CellText.Format(value, LinkProtocol.MaximumAnswer);
        CheckSize(text.Length);
        writer.WriteStringValue(text);
    }

    /// <summary>Refuses an answer that is too large.</summary>
    /// <param name="bytes">Size so far.</param>
    /// <exception cref="InvalidDataException">The size exceeds one message.</exception>
    private static void CheckSize(long bytes)
    {
        if (bytes > LinkProtocol.MaximumAnswer)
        {
            throw new InvalidDataException("The answer is larger than 1 MiB. Lower the row limit, or select fewer columns or shorter texts.");
        }
    }
}
