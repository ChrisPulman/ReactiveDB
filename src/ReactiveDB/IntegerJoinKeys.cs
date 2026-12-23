// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Reads logical join keys from borrowed integer batches.</summary>
internal static class IntegerJoinKeys
{
    /// <summary>Reads a selected physical value and validity bit.</summary>
    /// <param name="batch">Source column.</param>
    /// <param name="row">Logical position.</param>
    /// <param name="key">Non-null key, when present.</param>
    /// <returns>Whether the row has a key.</returns>
    internal static bool TryRead(in IntegerBatch batch, int row, out long key)
    {
        var index = batch.Selection is { } indices ? indices.Span[row] : row;
        ArgumentOutOfRangeException.ThrowIfNegative(index, nameof(batch));
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, batch.Values.Length, nameof(batch));
        if (batch.Validity is { } mask && (mask.Span[index / IntegerBatch.BitsPerWord] & (1UL << (index % IntegerBatch.BitsPerWord))) == 0)
        {
            key = default;
            return false;
        }

        key = batch.Values.Span[index];
        return true;
    }

    /// <summary>Snapshots all logical build positions, including nulls.</summary>
    /// <param name="index">Accumulated index.</param>
    /// <param name="batch">Borrowed build column.</param>
    /// <param name="token">Request cancellation.</param>
    internal static void Append(VectorJoinIndex<long> index, in IntegerBatch batch, CancellationToken token)
    {
        for (var row = 0; row < batch.Count; row++)
        {
            token.ThrowIfCancellationRequested();
            if (TryRead(in batch, row, out var key))
            {
                index.Add(key);
            }
            else
            {
                index.AddNull();
            }
        }
    }
}
