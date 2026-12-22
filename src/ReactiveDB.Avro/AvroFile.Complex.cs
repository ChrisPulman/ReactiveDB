// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;

namespace ReactiveDB;

/// <summary>Reads and writes Apache Avro object container files without generated serializers.</summary>
public static partial class AvroFile
{
    /// <summary>Writes a record in schema field order.</summary>
    /// <param name="output">Encoded output stream.</param>
    /// <param name="schema">Record schema.</param>
    /// <param name="record">Record values indexed by field name.</param>
    /// <param name="token">Execution cancellation.</param>
    /// <exception cref="InvalidDataException">A required field is missing or a field value is invalid.</exception>
    private static void WriteRecord(Stream output, JsonElement schema, IReadOnlyDictionary<string, object?> record, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        foreach (var field in schema.GetProperty("fields").EnumerateArray())
        {
            token.ThrowIfCancellationRequested();
            var name = field.GetProperty("name").GetString()!;
            if (!record.TryGetValue(name, out var value))
            {
                throw new InvalidDataException($"Missing Avro record field '{name}'.");
            }

            WriteValue(output, field.GetProperty("type"), value, token);
        }
    }

    /// <summary>Writes an array as a single Avro collection block.</summary>
    /// <param name="output">Encoded output stream.</param>
    /// <param name="schema">Array schema.</param>
    /// <param name="values">Array elements.</param>
    /// <param name="token">Execution cancellation.</param>
    /// <exception cref="InvalidDataException">The array exceeds the entry limit or an element is invalid.</exception>
    private static void WriteArray(Stream output, JsonElement schema, IReadOnlyList<object?> values, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (values.Count > MaximumEntries)
        {
            throw new InvalidDataException("Avro array exceeds the entry limit.");
        }

        var count = values.Count;
        if (count > 0)
        {
            WriteLong(output, count);
            var items = schema.GetProperty("items");
            for (var index = 0; index < count; index++)
            {
                token.ThrowIfCancellationRequested();
                WriteValue(output, items, values[index], token);
            }
        }

        WriteLong(output, 0);
    }
}
