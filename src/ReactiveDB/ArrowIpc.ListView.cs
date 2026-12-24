// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Validates and materializes Arrow list views.</summary>
public static partial class ArrowIpc
{
    /// <summary>Validates visible list-view ranges without adding potentially overflowing bounds.</summary>
    /// <param name="rows">The parent row count.</param>
    /// <param name="large">Whether offsets and sizes use signed 64-bit integers.</param>
    /// <param name="offsets">The start offsets buffer.</param>
    /// <param name="sizes">The list lengths buffer.</param>
    /// <param name="childRows">The child row count.</param>
    /// <param name="validity">The parent validity bitmap, or empty for all valid.</param>
    /// <returns>The total number of visible child slots, including overlapping ranges.</returns>
    /// <exception cref="FormatException">A buffer or visible range is malformed.</exception>
    /// <exception cref="InvalidDataException">The visible slot count exceeds the batch limit.</exception>
    private static int ValidateViews(int rows, bool large, ReadOnlyMemory<byte> offsets, ReadOnlyMemory<byte> sizes, int childRows, ReadOnlyMemory<byte> validity)
    {
        var width = large ? sizeof(long) : sizeof(int);
        if ((long)rows * width > offsets.Length || (long)rows * width > sizes.Length)
        {
            throw new FormatException("Arrow list-view buffers or row counts are invalid.");
        }

        var total = 0;
        for (var row = 0; row < rows; row++)
        {
            if (IsNull(validity.Span, row))
            {
                continue;
            }

            var start = ReadOffset(offsets.Span[(row * width)..], large);
            var size = ReadOffset(sizes.Span[(row * width)..], large);
            if (start < 0 || size < 0 || size > childRows - start)
            {
                throw new FormatException("Arrow list-view range exceeds the child values.");
            }

            if (size > MaximumBatchRows - total)
            {
                throw new InvalidDataException("Arrow list-view visible slots exceed the supported record batch limit.");
            }

            total += (int)size;
        }

        return total;
    }

    /// <summary>Materializes visible list-view ranges into independently owned row arrays.</summary>
    /// <param name="rows">The parent row count.</param>
    /// <param name="large">Whether offsets and sizes use signed 64-bit integers.</param>
    /// <param name="offsets">The start offsets buffer.</param>
    /// <param name="sizes">The list lengths buffer.</param>
    /// <param name="child">The materialized child values.</param>
    /// <param name="validity">The parent validity bitmap.</param>
    /// <returns>Owned arrays for present rows and null for absent rows.</returns>
    private static object?[] ReadViews(int rows, bool large, ReadOnlyMemory<byte> offsets, ReadOnlyMemory<byte> sizes, object?[] child, ReadOnlyMemory<byte> validity)
    {
        var values = new object?[rows];
        var highWater = 0;
        var remaining = (long)MaximumBodyBytes;
        var width = large ? sizeof(long) : sizeof(int);
        for (var row = 0; row < rows; row++)
        {
            if (IsNull(validity.Span, row))
            {
                continue;
            }

            var start = (int)ReadOffset(offsets.Span[(row * width)..], large);
            var size = (int)ReadOffset(sizes.Span[(row * width)..], large);
            var items = child.AsSpan(start, size).ToArray();
            var shared = Math.Min(highWater - start, size);
            for (var index = 0; index < shared; index++)
            {
                items[index] = CopyNested(items[index], ref remaining);
            }

            highWater = Math.Max(highWater, start + size);
            values[row] = items;
        }

        return values;
    }
}
