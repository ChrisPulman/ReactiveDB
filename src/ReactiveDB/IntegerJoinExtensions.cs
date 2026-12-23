// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Bounded output hash joins over asynchronous integer key columns.</summary>
public static class IntegerJoinExtensions
{
    /// <summary>Operations over the probe stream.</summary>
    /// <param name="left">Left key batches, consumed once after the build completes.</param>
    extension(IAsyncEnumerable<IntegerBatch> left)
    {
        /// <summary>Joins logical key rows and streams owned batches of global row positions.</summary>
        /// <param name="right">Right key batches to index.</param>
        /// <param name="kind">Which matching and unmatched rows to emit.</param>
        /// <param name="batchSize">Positive maximum number of matches per output batch.</param>
        /// <param name="cancellationToken">Cancellation for both enumerators and all join operations.</param>
        /// <returns>A lazy sequence of nonempty batches, safe to retain after enumeration.</returns>
        /// <exception cref="ArgumentNullException">An input is null.</exception>
        /// <exception cref="ArgumentOutOfRangeException">Invalid join kind or batch size.</exception>
        /// <remarks>
        /// The right stream must be finite and fit in an in-memory, Int32-indexed build table.
        /// A source may reuse its buffers on its next advance. Nulls never match.
        /// Output follows left order, then right order within a match, followed by unmatched
        /// right rows in their original order for right and full joins.
        /// </remarks>
        public IAsyncEnumerable<ReadOnlyMemory<IntegerJoinMatch>> JoinIntegersAsync(
            IAsyncEnumerable<IntegerBatch> right,
            IntegerJoinKind kind,
            int batchSize,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(left);
            ArgumentNullException.ThrowIfNull(right);
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(batchSize);
            if (kind is < IntegerJoinKind.Inner or > IntegerJoinKind.Anti)
            {
                throw new ArgumentOutOfRangeException(nameof(kind));
            }

            return Join(left, right, kind, batchSize, cancellationToken);
        }
    }

    /// <summary>Indexes the build side before requesting the first probe batch.</summary>
    /// <param name="left">Probe batches.</param>
    /// <param name="right">Build batches.</param>
    /// <param name="kind">Join semantics.</param>
    /// <param name="size">Output limit.</param>
    /// <param name="token">Enumeration cancellation.</param>
    /// <returns>Owned buffers of logical positions.</returns>
    private static async IAsyncEnumerable<ReadOnlyMemory<IntegerJoinMatch>> Join(
        IAsyncEnumerable<IntegerBatch> left,
        IAsyncEnumerable<IntegerBatch> right,
        IntegerJoinKind kind,
        int size,
        [EnumeratorCancellation] CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var index = new VectorJoinIndex<long>();
        await foreach (var batch in right.WithCancellation(token).ConfigureAwait(false))
        {
            IntegerJoinKeys.Append(index, batch, token);
        }

        token.ThrowIfCancellationRequested();
        var cursor = new IntegerJoinCursor(index, kind);
        var buffer = new IntegerJoinMatch[size];
        await foreach (var probe in left.WithCancellation(token).ConfigureAwait(false))
        {
            token.ThrowIfCancellationRequested();
            int count;
            while ((count = cursor.Read(probe, buffer, token)) > 0)
            {
                yield return buffer.AsMemory(0, count);
                token.ThrowIfCancellationRequested();
                buffer = new IntegerJoinMatch[size];
            }
        }

        token.ThrowIfCancellationRequested();
        int remaining;
        while ((remaining = cursor.Finish(buffer, token)) > 0)
        {
            yield return buffer.AsMemory(0, remaining);
            token.ThrowIfCancellationRequested();
            buffer = new IntegerJoinMatch[size];
        }
    }
}
