// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Reads and writes Apache Avro object container files.</summary>
public static partial class AvroFile
{
    /// <summary>Reads map entries from positive or size-delimited blocks.</summary>
    /// <param name="source">Encoded input stream.</param>
    /// <param name="schema">Map schema containing the value schema.</param>
    /// <param name="depth">Current schema nesting depth.</param>
    /// <param name="token">Execution cancellation.</param>
    /// <returns>A dictionary of decoded map entries.</returns>
    /// <exception cref="InvalidDataException">Entries are duplicated or collection limits are exceeded.</exception>
    private static Dictionary<string, object?> Map(Stream source, Node schema, int depth, CancellationToken token)
    {
        var result = new Dictionary<string, object?>(StringComparer.Ordinal);
        var values = schema.Element!;
        while (true)
        {
            token.ThrowIfCancellationRequested();
            var count = Long(source, token);
            if (count == 0)
            {
                return result;
            }

            var sized = count < 0;
            count = Count(count);
            if (result.Count + count > MaximumEntries)
            {
                throw new InvalidDataException("Avro map exceeds the entry limit.");
            }

            ChargeAllocation(source, count * RecordAllocationBytes);
            using var block = sized ? ReadCollectionBlock(source, token) : null;
            var input = block ?? source;
            for (long index = 0; index < count; index++)
            {
                token.ThrowIfCancellationRequested();
                var key = Utf8.GetString(Bytes(input, token));
                if (!result.TryAdd(key, Value(input, values, depth, token)))
                {
                    throw new InvalidDataException("Duplicate Avro map key.");
                }
            }

            Complete(block);
        }
    }

    /// <summary>Writes a bounded map in enumeration order.</summary>
    /// <param name="output">Encoded output stream.</param>
    /// <param name="schema">Map schema containing the value schema.</param>
    /// <param name="values">Map entries to encode.</param>
    /// <param name="depth">Current schema nesting depth.</param>
    /// <param name="token">Execution cancellation.</param>
    /// <exception cref="InvalidDataException">The map exceeds the entry limit or has invalid entries.</exception>
    private static void WriteMap(Stream output, Node schema, IReadOnlyDictionary<string, object?> values, int depth, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (values.Count > MaximumEntries)
        {
            throw new InvalidDataException("Avro map exceeds the entry limit.");
        }

        if (values.Count != 0)
        {
            WriteLong(output, values.Count);
            var valueSchema = schema.Element!;
            var keys = new HashSet<string>(StringComparer.Ordinal);
            foreach (var entry in values)
            {
                token.ThrowIfCancellationRequested();
                if (entry.Key is null || !keys.Add(entry.Key) || keys.Count > values.Count)
                {
                    throw new InvalidDataException("Invalid Avro map entries.");
                }

                WriteString(output, entry.Key);
                WriteValue(output, valueSchema, entry.Value, depth, token);
            }

            if (keys.Count != values.Count)
            {
                throw new InvalidDataException("Avro map count does not match its entries.");
            }
        }

        WriteLong(output, 0);
    }
}
