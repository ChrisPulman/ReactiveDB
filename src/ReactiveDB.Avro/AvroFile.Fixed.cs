// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;

namespace ReactiveDB;

/// <summary>Reads and writes Apache Avro object container files without generated serializers.</summary>
public static partial class AvroFile
{
    /// <summary>Reads a fixed-size byte sequence.</summary>
    /// <param name="source">Encoded input stream.</param>
    /// <param name="schema">Fixed schema.</param>
    /// <param name="token">Execution cancellation.</param>
    /// <returns>The decoded byte sequence.</returns>
    /// <exception cref="InvalidDataException">The fixed size is invalid.</exception>
    /// <exception cref="EndOfStreamException">The encoded input is truncated.</exception>
    private static byte[] FixedValue(Stream source, JsonElement schema, CancellationToken token)
    {
        ValidateFixed(schema);
        return Fixed(source, schema.GetProperty("size").GetInt32(), token);
    }

    /// <summary>Validates the size of a fixed schema.</summary>
    /// <param name="schema">Fixed schema.</param>
    /// <exception cref="InvalidDataException">The fixed size is missing or invalid.</exception>
    private static void ValidateFixed(JsonElement schema)
    {
        if (schema.ValueKind != JsonValueKind.Object
            || !schema.TryGetProperty("size", out var size)
            || size.ValueKind != JsonValueKind.Number
            || !size.TryGetInt32(out var length)
            || length is < 1 or > MaximumBytes)
        {
            throw new InvalidDataException("Invalid Avro fixed size.");
        }
    }

    /// <summary>Writes a fixed-size byte sequence without a length prefix.</summary>
    /// <param name="output">Encoded output stream.</param>
    /// <param name="schema">Fixed schema.</param>
    /// <param name="value">Bytes to encode.</param>
    /// <exception cref="InvalidDataException">The fixed size or value length is invalid.</exception>
    private static void WriteFixed(Stream output, JsonElement schema, byte[] value)
    {
        ValidateFixed(schema);
        if (value.Length != schema.GetProperty("size").GetInt32())
        {
            throw new InvalidDataException("Avro fixed value length does not match its schema.");
        }

        output.Write(value);
    }
}
