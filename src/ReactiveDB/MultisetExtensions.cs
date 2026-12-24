// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Multiset operations over asynchronous rows.</summary>
public static class MultisetExtensions
{
    /// <summary>Multiset operations on a sequence.</summary>
    /// <typeparam name="T">The row type.</typeparam>
    /// <param name="source">The left sequence.</param>
    extension<T>(IAsyncEnumerable<T> source)
    {
        /// <summary>Uses default row equality for the multiset operation.</summary>
        /// <param name="other">The right sequence, which is buffered.</param>
        /// <returns>The resulting rows.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public IAsyncEnumerable<T> IntersectAll(IAsyncEnumerable<T> other) => source.IntersectAll(other, null);

        /// <summary>Returns left rows occurring in both sequences, preserving duplicate counts and left order.</summary>
        /// <param name="other">The right sequence, which is buffered.</param>
        /// <param name="comparer">The row equality comparer, or null for default equality.</param>
        /// <returns>The multiset intersection.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public IAsyncEnumerable<T> IntersectAll(IAsyncEnumerable<T> other, IEqualityComparer<T>? comparer) =>
            source.IntersectAll(other, comparer, CancellationToken.None);

        /// <summary>Returns left rows occurring in both sequences, preserving duplicate counts and left order.</summary>
        /// <param name="other">The right sequence, which is buffered.</param>
        /// <param name="comparer">The row equality comparer, or null for default equality.</param>
        /// <param name="cancellationToken">Cancellation for enumeration.</param>
        /// <returns>The multiset intersection.</returns>
        public IAsyncEnumerable<T> IntersectAll(IAsyncEnumerable<T> other, IEqualityComparer<T>? comparer, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(source);
            ArgumentNullException.ThrowIfNull(other);
            return Core(source, other, comparer, true, cancellationToken);
        }

        /// <summary>Uses default row equality for the multiset operation.</summary>
        /// <param name="other">The right sequence, which is buffered.</param>
        /// <returns>The resulting rows.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public IAsyncEnumerable<T> ExceptAll(IAsyncEnumerable<T> other) => source.ExceptAll(other, null);

        /// <summary>Subtracts right row counts from left row counts, preserving left order.</summary>
        /// <param name="other">The right sequence, which is buffered.</param>
        /// <param name="comparer">The row equality comparer, or null for default equality.</param>
        /// <returns>The multiset difference.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public IAsyncEnumerable<T> ExceptAll(IAsyncEnumerable<T> other, IEqualityComparer<T>? comparer) =>
            source.ExceptAll(other, comparer, CancellationToken.None);

        /// <summary>Subtracts right row counts from left row counts, preserving left order.</summary>
        /// <param name="other">The right sequence, which is buffered.</param>
        /// <param name="comparer">The row equality comparer, or null for default equality.</param>
        /// <param name="cancellationToken">Cancellation for enumeration.</param>
        /// <returns>The multiset difference.</returns>
        public IAsyncEnumerable<T> ExceptAll(IAsyncEnumerable<T> other, IEqualityComparer<T>? comparer, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(source);
            ArgumentNullException.ThrowIfNull(other);
            return Core(source, other, comparer, false, cancellationToken);
        }
    }

    /// <summary>Counts the right rows and consumes their occurrences against the left rows.</summary>
    /// <typeparam name="T">The row type.</typeparam>
    /// <param name="source">Left rows.</param>
    /// <param name="other">Right rows.</param>
    /// <param name="comparer">The row comparer.</param>
    /// <param name="intersection">Whether to emit matches.</param>
    /// <param name="cancellationToken">Enumeration cancellation.</param>
    /// <returns>The resulting rows.</returns>
    private static async IAsyncEnumerable<T> Core<T>(
        IAsyncEnumerable<T> source,
        IAsyncEnumerable<T> other,
        IEqualityComparer<T>? comparer,
        bool intersection,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var limits = SqlStatementLimits.Active;
        var counts = new Dictionary<RowKey<T>, long>(new RowKeyComparer<T>(comparer ?? EqualityComparer<T>.Default));
        await foreach (var row in other.WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var key = new RowKey<T>(row);
            if (!counts.TryGetValue(key, out var count))
            {
                limits.CheckBuffer(counts.Count + 1L);
            }

            counts[key] = checked(count + 1);
        }

        await foreach (var row in source.WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var key = new RowKey<T>(row);
            var matched = counts.TryGetValue(key, out var count) && count > 0;
            if (matched)
            {
                counts[key] = count - 1;
            }

            if (matched == intersection)
            {
                yield return row;
            }
        }
    }

    /// <summary>Allows null rows to be dictionary keys.</summary>
    /// <typeparam name="T">The row type.</typeparam>
    /// <param name="Value">The wrapped row.</param>
    private readonly record struct RowKey<T>(T Value);

    /// <summary>Delegates row equality to the supplied comparer.</summary>
    /// <typeparam name="T">The row type.</typeparam>
    /// <param name="comparer">The supplied row comparer.</param>
    private sealed class RowKeyComparer<T>(IEqualityComparer<T> comparer) : IEqualityComparer<RowKey<T>>
    {
        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool Equals(RowKey<T> x, RowKey<T> y) => comparer.Equals(x.Value, y.Value);

        /// <inheritdoc/>
        public int GetHashCode(RowKey<T> obj) => obj.Value is null ? 0 : comparer.GetHashCode(obj.Value);
    }
}
