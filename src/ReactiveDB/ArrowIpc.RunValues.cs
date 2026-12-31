// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;

namespace ReactiveDB;

/// <summary>Validates and expands Arrow run-end encoded values.</summary>
public static partial class ArrowIpc
{
    /// <summary>Validates the complete signed run-end sequence before materialization.</summary>
    /// <param name="data">The run-end buffer.</param>
    /// <param name="width">The byte width of each signed run end.</param>
    /// <param name="runs">The physical run count.</param>
    /// <param name="rows">The logical row count.</param>
    /// <exception cref="FormatException">The width, counts, buffer or run ends are invalid.</exception>
    private static void ValidateRunEnds(ReadOnlyMemory<byte> data, int width, int runs, int rows)
    {
        if ((long)runs * width > data.Length)
        {
            throw new FormatException("Arrow run-end buffer or counts are invalid.");
        }

        var previous = 0L;
        var span = data.Span;
        for (var run = 0; run < runs; run++)
        {
            var end = ReadRunEnd(span[(run * width)..], width);
            if (end <= previous || end > rows)
            {
                throw new FormatException("Arrow run ends must be positive, strictly increasing and within the row count.");
            }

            previous = end;
        }

        if (previous != rows)
        {
            throw new FormatException("The final Arrow run end must equal the row count.");
        }
    }

    /// <summary>Expands physical values while retaining independent mutable row payloads.</summary>
    /// <param name="data">The signed run-end buffer.</param>
    /// <param name="width">The byte width of each signed run end.</param>
    /// <param name="values">One decoded value per physical run.</param>
    /// <param name="rows">The logical row count.</param>
    /// <param name="remaining">Remaining budget for repeated mutable payload copies.</param>
    /// <returns>The expanded logical values.</returns>
    /// <exception cref="FormatException">The run-end encoding is malformed.</exception>
    private static object?[] ExpandRuns(ReadOnlyMemory<byte> data, int width, object?[] values, int rows, ref long remaining)
    {
        var expanded = new object?[rows];
        var start = 0;
        var span = data.Span;
        for (var run = 0; run < values.Length; run++)
        {
            var end = (int)ReadRunEnd(span[(run * width)..], width);
            var value = values[run];
            if (value is byte[] or object?[] or KeyValuePair<object, object?>[] or Dictionary<string, object?> or ArrowUnionValue)
            {
                expanded[start] = value;
                for (var row = start + 1; row < end; row++)
                {
                    expanded[row] = CopyNested(value, ref remaining);
                }
            }
            else
            {
                expanded.AsSpan(start, end - start).Fill(value);
            }

            start = end;
        }

        return expanded;
    }

    /// <summary>Reads a signed run end without allocating a boxed integer.</summary>
    /// <param name="data">Bytes beginning at the run end.</param>
    /// <param name="width">The validated byte width.</param>
    /// <returns>The signed run end.</returns>
    private static long ReadRunEnd(ReadOnlySpan<byte> data, int width) => width switch
    {
        sizeof(short) => BinaryPrimitives.ReadInt16LittleEndian(data),
        sizeof(int) => BinaryPrimitives.ReadInt32LittleEndian(data),
        _ => BinaryPrimitives.ReadInt64LittleEndian(data),
    };
}
