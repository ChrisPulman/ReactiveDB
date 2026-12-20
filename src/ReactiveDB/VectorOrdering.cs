// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Stable null-aware ordering of borrowed integer batches.</summary>
internal static class VectorOrdering
{
    /// <summary>Children per node in the binary candidate heap.</summary>
    private const int Children = 2;

    /// <summary>Sorts every logical row and emits physical indices, preserving logical order for ties.</summary>
    /// <param name="batch">Borrowed input, including repeated selections.</param>
    /// <param name="descending">Whether larger values precede smaller values.</param>
    /// <param name="nullsFirst">Whether nulls precede values, independently of direction.</param>
    /// <param name="destination">Receives every physical index.</param>
    /// <param name="cancellationToken">Processing cancellation.</param>
    /// <returns>The number of rows written.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static int Sort(in VectorBatch<long> batch, bool descending, bool nullsFirst, Span<int> destination, CancellationToken cancellationToken) =>
        Top(batch, batch.Count, descending, nullsFirst, destination, cancellationToken);

    /// <summary>Selects the first N rows in stable sorted order using O(N) scratch space and O(rows log N) work.</summary>
    /// <param name="batch">Borrowed input, including repeated selections.</param>
    /// <param name="limit">Maximum rows to select; nonnegative.</param>
    /// <param name="descending">Whether larger values precede smaller values.</param>
    /// <param name="nullsFirst">Whether nulls precede values, independently of direction.</param>
    /// <param name="destination">Receives min(limit, batch.Count) physical indices.</param>
    /// <param name="cancellationToken">Processing cancellation; checked before allocation and throughout processing.</param>
    /// <returns>The number of rows written.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The limit is negative.</exception>
    /// <exception cref="ArgumentException">The destination is too short.</exception>
    internal static int Top(in VectorBatch<long> batch, int limit, bool descending, bool nullsFirst, Span<int> destination, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(limit);
        var count = Math.Min(limit, batch.Count);
        if (destination.Length < count)
        {
            throw new ArgumentException("The destination must hold every selected row.", nameof(destination));
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (count == 0)
        {
            return 0;
        }

        var heap = new Entry[count];
        for (var row = 0; row < batch.Count; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var valid = batch.TryRead(row, out var value);
            var entry = new Entry(value, valid, row, batch.Physical(row));
            if (row < count)
            {
                heap[row] = entry;
                var child = row;
                while (child > 0)
                {
                    var parent = (child - 1) / Children;
                    if (Compare(heap[child], heap[parent], descending, nullsFirst) <= 0)
                    {
                        break;
                    }

                    (heap[parent], heap[child]) = (heap[child], heap[parent]);
                    child = parent;
                }
            }
            else if (Compare(entry, heap[0], descending, nullsFirst) < 0)
            {
                heap[0] = entry;
                Sift(heap, count, descending, nullsFirst, cancellationToken);
            }
        }

        for (var end = count - 1; end > 0; end--)
        {
            (heap[0], heap[end]) = (heap[end], heap[0]);
            Sift(heap, end, descending, nullsFirst, cancellationToken);
        }

        for (var row = 0; row < count; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            destination[row] = heap[row].Physical;
        }

        return count;
    }

    /// <summary>Restores a maximum heap after replacing its root.</summary>
    /// <param name="heap">Candidate entries.</param>
    /// <param name="count">Active heap length.</param>
    /// <param name="descending">Sort direction.</param>
    /// <param name="nullsFirst">Null placement.</param>
    /// <param name="cancellationToken">Processing cancellation.</param>
    private static void Sift(Entry[] heap, int count, bool descending, bool nullsFirst, CancellationToken cancellationToken)
    {
        var parent = 0;
        while (parent < count / Children)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var child = (parent * Children) + 1;
            if (child + 1 < count && Compare(heap[child], heap[child + 1], descending, nullsFirst) < 0)
            {
                child++;
            }

            if (Compare(heap[parent], heap[child], descending, nullsFirst) >= 0)
            {
                break;
            }

            (heap[parent], heap[child]) = (heap[child], heap[parent]);
            parent = child;
        }
    }

    /// <summary>Compares keys with a logical position tie breaker.</summary>
    /// <param name="left">Left candidate.</param>
    /// <param name="right">Right candidate.</param>
    /// <param name="descending">Sort direction.</param>
    /// <param name="nullsFirst">Null placement.</param>
    /// <returns>The candidate ordering.</returns>
    private static int Compare(Entry left, Entry right, bool descending, bool nullsFirst)
    {
        if (left.Valid != right.Valid)
        {
            return left.Valid == nullsFirst ? 1 : -1;
        }

        var order = left.Valid ? left.Value.CompareTo(right.Value) : 0;
        if (order != 0)
        {
            return descending ? -order : order;
        }

        return left.Logical.CompareTo(right.Logical);
    }

    /// <summary>A decoded candidate with stable logical identity and physical output position.</summary>
    /// <param name="Value">Decoded integer.</param>
    /// <param name="Valid">Whether the value is non-null.</param>
    /// <param name="Logical">Original logical position for ties.</param>
    /// <param name="Physical">Physical output position.</param>
    private readonly record struct Entry(long Value, bool Valid, int Logical, int Physical);
}
