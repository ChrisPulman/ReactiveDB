// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Computes rolling statistics over logical integer rows.</summary>
public static class IntegerWindowExtensions
{
    /// <summary>Provides rolling aggregates.</summary>
    /// <param name="batches">Borrowed batches in logical stream order.</param>
    extension(IAsyncEnumerable<IntegerBatch> batches)
    {
        /// <summary>Streams trimmed inclusive ROWS windows across batch boundaries.</summary>
        /// <param name="preceding">Maximum preceding rows in each frame.</param>
        /// <param name="following">Maximum following rows in each frame.</param>
        /// <param name="cancellationToken">Cancels input and output enumeration.</param>
        /// <returns>One window per logical input row.</returns>
        /// <exception cref="ArgumentNullException">The batch sequence is null.</exception>
        /// <exception cref="ArgumentOutOfRangeException">A frame bound is negative or the width is too large.</exception>
        public IAsyncEnumerable<IntegerWindow> WindowsAsync(
            int preceding,
            int following,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(batches);
            var width = Width(preceding, following);
            return StreamAsync(batches, preceding, following, width, cancellationToken);
        }
    }

    /// <summary>Provides rolling aggregates.</summary>
    /// <param name="batch">Borrowed integer rows.</param>
    extension(IntegerBatch batch)
    {
        /// <summary>Writes one trimmed inclusive ROWS window per logical batch row.</summary>
        /// <param name="preceding">Maximum preceding rows in each frame.</param>
        /// <param name="following">Maximum following rows in each frame.</param>
        /// <param name="destination">Storage for at least one result per logical row.</param>
        /// <exception cref="ArgumentOutOfRangeException">A frame bound is negative or the width is too large.</exception>
        /// <exception cref="ArgumentException">The destination is too short.</exception>
        public void WriteWindows(int preceding, int following, Span<IntegerWindow> destination)
        {
            var width = Width(preceding, following);
            if (destination.Length < batch.Count)
            {
                throw new ArgumentException("The destination must hold every logical row.", nameof(destination));
            }

            if (batch.Count == 0)
            {
                return;
            }

            var buffer = new IntegerWindowBuffer(Math.Min(width, batch.Count));
            try
            {
                var pending = 0;
                var output = 0;
                for (var index = 0; index < batch.Count; index++)
                {
                    buffer.Add(Value(batch, index));
                    pending++;
                    if (pending <= following)
                    {
                        continue;
                    }

                    destination[output] = Take(ref buffer, preceding, ref pending);
                    output++;
                }

                while (pending > 0)
                {
                    destination[output] = Take(ref buffer, preceding, ref pending);
                    output++;
                }
            }
            finally
            {
                buffer.Dispose();
            }
        }
    }

    /// <summary>Validates frame bounds and computes their inclusive width.</summary>
    /// <param name="preceding">Preceding bound.</param>
    /// <param name="following">Following bound.</param>
    /// <returns>The validated frame width.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A bound is negative or their combined width is too large.</exception>
    private static int Width(int preceding, int following)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(preceding);
        ArgumentOutOfRangeException.ThrowIfNegative(following);
        var width = (long)preceding + following + 1;
        ArgumentOutOfRangeException.ThrowIfGreaterThan(width, Array.MaxLength, nameof(following));
        return (int)width;
    }

    /// <summary>Retrieves one selected logical value without retaining borrowed memory.</summary>
    /// <param name="batch">Current batch.</param>
    /// <param name="index">Logical row index.</param>
    /// <returns>The integer or null.</returns>
    private static int? Value(in IntegerBatch batch, int index)
    {
        var physical = batch.Selection is { } selection ? selection.Span[index] : index;
        return batch.Validity is { } validity && (validity.Span[physical / IntegerBatch.BitsPerWord] & (1UL << (physical % IntegerBatch.BitsPerWord))) == 0
            ? null
            : batch.Values.Span[physical];
    }

    /// <summary>Copies the current frame and removes rows no longer needed by the next frame.</summary>
    /// <param name="buffer">Current frame.</param>
    /// <param name="preceding">Maximum preceding rows.</param>
    /// <param name="pending">Input rows whose windows have not yet been emitted.</param>
    /// <returns>The next complete or trimmed window.</returns>
    private static IntegerWindow Take(ref IntegerWindowBuffer buffer, int preceding, ref int pending)
    {
        var result = buffer.Current;
        pending--;
        if (result.RowCount > preceding + pending)
        {
            buffer.RemoveFirst();
        }

        return result;
    }

    /// <summary>Consumes rows with bounded following lookahead and emits the final tail.</summary>
    /// <param name="batches">Input batches.</param>
    /// <param name="preceding">Maximum preceding rows.</param>
    /// <param name="following">Maximum following rows.</param>
    /// <param name="width">Validated frame capacity.</param>
    /// <param name="cancellationToken">Enumeration cancellation.</param>
    /// <returns>Rolling windows in input order.</returns>
    private static async IAsyncEnumerable<IntegerWindow> StreamAsync(
        IAsyncEnumerable<IntegerBatch> batches,
        int preceding,
        int following,
        int width,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var buffer = new IntegerWindowBuffer(width);
        try
        {
            var pending = 0;
            await foreach (var batch in batches.WithCancellation(cancellationToken).ConfigureAwait(false))
            {
                cancellationToken.ThrowIfCancellationRequested();
                for (var index = 0; index < batch.Count; index++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    buffer.Add(Value(batch, index));
                    pending++;
                    if (pending > following)
                    {
                        yield return Take(ref buffer, preceding, ref pending);
                    }
                }

                cancellationToken.ThrowIfCancellationRequested();
            }

            cancellationToken.ThrowIfCancellationRequested();
            while (pending > 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                yield return Take(ref buffer, preceding, ref pending);
            }
        }
        finally
        {
            buffer.Dispose();
        }
    }
}
