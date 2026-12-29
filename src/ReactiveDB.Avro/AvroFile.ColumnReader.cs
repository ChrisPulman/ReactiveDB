// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;

namespace ReactiveDB;

/// <summary>Reads only requested fields while checking the wire format of skipped values.</summary>
public static partial class AvroFile
{
    /// <summary>Validates omitted text without allocating a string.</summary>
    /// <param name="source">Decoded block positioned at the string length.</param>
    /// <param name="token">Read cancellation.</param>
    /// <exception cref="EndOfStreamException">The string exceeds the block.</exception>
    /// <exception cref="InvalidDataException">The string is not UTF-8.</exception>
    private static void SkipUtf8(MemoryStream source, CancellationToken token)
    {
        const int stackLimit = 256;
        var size = ByteCount(Long(source, token));
        if (size > source.Length - source.Position)
        {
            throw new EndOfStreamException();
        }

        if (size <= stackLimit)
        {
            Span<byte> bytes = stackalloc byte[size];
            source.ReadExactly(bytes);
            CheckText(bytes);
            return;
        }

        var buffer = ArrayPool<byte>.Shared.Rent(size);
        try
        {
            source.ReadExactly(buffer.AsSpan(0, size));
            CheckText(buffer.AsSpan(0, size));
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer, clearArray: true);
        }
    }

    /// <summary>Per-enumeration field mapping and scratch values in requested order.</summary>
    /// <param name="schema">Writer record definition.</param>
    /// <param name="columns">Snapshot of requested field names.</param>
    private sealed class ColumnReader(Node schema, string[] columns)
    {
        /// <summary>Output position for each field or a negative value to discard it.</summary>
        private readonly int[] _positions = BindColumns(schema, columns);

        /// <summary>Reused references to the current record's selected values.</summary>
        private readonly object?[] _values = new object?[columns.Length];

        /// <summary>Scans one record in wire order, retaining only selected values.</summary>
        /// <param name="source">Block positioned at the record start.</param>
        /// <param name="token">Read cancellation.</param>
        /// <returns>Independent field dictionary in caller order.</returns>
        internal Dictionary<string, object?> Read(MemoryStream source, CancellationToken token)
        {
            ChargeAllocation(source, RecordAllocationBytes * (1L + columns.Length));
            for (var index = 0; index < _positions.Length; index++)
            {
                var type = schema.Fields[index].Type;
                var position = _positions[index];
                if (position < 0)
                {
                    SkipDatum(source, type, 1, token);
                    continue;
                }

                _values[position] = Value(source, type, 1, token);
            }

            var result = new Dictionary<string, object?>(columns.Length, StringComparer.Ordinal);
            for (var position = 0; position < columns.Length; position++)
            {
                result.Add(columns[position], _values[position]);
            }

            return result;
        }
    }
}
