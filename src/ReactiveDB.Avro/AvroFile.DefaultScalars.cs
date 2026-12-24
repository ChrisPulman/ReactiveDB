// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;

namespace ReactiveDB;

/// <summary>Reads and writes Apache Avro object container files.</summary>
public static partial class AvroFile
{
    /// <summary>Validates a scalar schema default and creates its physical value.</summary>
    /// <param name="schema">Resolved scalar schema.</param>
    /// <param name="value">JSON default value.</param>
    /// <returns>The matching physical value.</returns>
    /// <exception cref="InvalidDataException">The JSON default does not match the schema.</exception>
    private static object? ScalarDefault(Node schema, JsonElement value) => schema.Kind switch
    {
        "null" when value.ValueKind == JsonValueKind.Null => null,
        "boolean" when value.ValueKind is JsonValueKind.True or JsonValueKind.False => value.GetBoolean(),
        "null" or "boolean" => throw new InvalidDataException("Avro default does not match its scalar schema."),
        "string" or "bytes" or "enum" or "fixed" => TextDefault(schema, value),
        _ => NumericDefault(schema, value),
    };

    /// <summary>Converts a numeric JSON default without accepting overflow.</summary>
    /// <param name="schema">Numeric schema.</param>
    /// <param name="value">JSON default value.</param>
    /// <returns>A boxed value with the schema's physical numeric type.</returns>
    /// <exception cref="InvalidDataException">The number is invalid or out of range.</exception>
    private static object NumericDefault(Node schema, JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.Number)
        {
            throw new InvalidDataException("Avro numeric default must be a number.");
        }

        if (schema.Kind == "float")
        {
            var single = value.GetSingle();
            return float.IsFinite(single) ? single : throw new InvalidDataException("Invalid Avro float default.");
        }

        if (schema.Kind == "double")
        {
            var number = value.GetDouble();
            return double.IsFinite(number) ? number : throw new InvalidDataException("Invalid Avro double default.");
        }

        if (schema.Kind == "int")
        {
            return value.TryGetInt32(out var integer) ? integer : throw new InvalidDataException("Invalid Avro int default.");
        }

        return value.TryGetInt64(out var wide) ? wide : throw new InvalidDataException("Invalid Avro long default.");
    }

    /// <summary>Validates a text, enum or byte-string default.</summary>
    /// <param name="schema">Text-like schema.</param>
    /// <param name="value">JSON default value.</param>
    /// <returns>A string or byte array as required by the schema.</returns>
    /// <exception cref="InvalidDataException">The default has an invalid shape or content.</exception>
    private static object TextDefault(Node schema, JsonElement value)
    {
        var text = DefaultString(value);
        if (schema.Kind == "string")
        {
            return text;
        }

        if (schema.Kind == "enum")
        {
            return System.Array.IndexOf(schema.Symbols, text) >= 0 ? text : throw new InvalidDataException("Avro enum default is not a declared symbol.");
        }

        return DefaultBytes(schema, text);
    }

    /// <summary>Reads a valid Unicode JSON string.</summary>
    /// <param name="value">JSON default value.</param>
    /// <returns>The decoded text.</returns>
    /// <exception cref="InvalidDataException">The value is not valid Unicode text.</exception>
    private static string DefaultString(JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.String)
        {
            throw new InvalidDataException("Avro default must be a string.");
        }

        try
        {
            var text = value.GetString()!;
            CheckSize(Utf8.GetByteCount(text));
            return text;
        }
        catch (InvalidOperationException error)
        {
            throw new InvalidDataException("Avro default contains invalid Unicode text.", error);
        }
    }

    /// <summary>Maps Avro byte-string code points directly to bytes and checks fixed size.</summary>
    /// <param name="schema">Bytes or fixed schema.</param>
    /// <param name="text">JSON string value.</param>
    /// <returns>Decoded bytes.</returns>
    /// <exception cref="InvalidDataException">A character or fixed length is invalid.</exception>
    private static byte[] DefaultBytes(Node schema, string text)
    {
        if (schema.Kind == "fixed" && text.Length != schema.Size)
        {
            throw new InvalidDataException("Avro fixed default has an invalid length.");
        }

        var bytes = new byte[text.Length];
        for (var index = 0; index < text.Length; index++)
        {
            if (text[index] > byte.MaxValue)
            {
                throw new InvalidDataException("Avro byte default contains a character above U+00FF.");
            }

            bytes[index] = (byte)text[index];
        }

        return bytes;
    }
}
