// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Streams of typed batches through filter and aggregate operators.</summary>
/// <remarks>Cancellation is checked before every batch and every chunk within it.</remarks>
internal static class VectorBatchStreamExtensions
{
    /// <summary>Operators over double batch streams.</summary>
    /// <param name="source">Input batches.</param>
    extension(IAsyncEnumerable<VectorBatch<double>> source)
    {
        /// <summary>Computes SUM, COUNT, MIN and MAX over every non-null logical row.</summary>
        /// <param name="mode">Implementation to use.</param>
        /// <param name="cancellationToken">Enumeration and processing cancellation.</param>
        /// <returns>Statistics with the sum accumulated in logical order.</returns>
        internal async ValueTask<DoubleReduction> AggregateAsync(VectorExecution mode, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(source);
            cancellationToken.ThrowIfCancellationRequested();
            var state = default(DoubleAggregate);
            var enumerator = source.GetAsyncEnumerator(cancellationToken);
            await using var cleanup = enumerator.ConfigureAwait(false);
            while (await enumerator.MoveNextAsync().ConfigureAwait(false))
            {
                cancellationToken.ThrowIfCancellationRequested();
                VectorOperators.Reduce(enumerator.Current, mode, ref state, cancellationToken);
            }

            return state.Result;
        }

        /// <summary>Keeps rows satisfying a comparison as selections over the borrowed columns.</summary>
        /// <param name="comparison">Comparison against the constant.</param>
        /// <param name="constant">Right operand.</param>
        /// <param name="mode">Implementation to use.</param>
        /// <param name="cancellationToken">Enumeration and processing cancellation.</param>
        /// <returns>One batch per input batch, possibly empty, with an owned selection.</returns>
        internal IAsyncEnumerable<VectorBatch<double>> Where(VectorComparison comparison, double constant, VectorExecution mode, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(source);
            return Filter<double, DoubleVectorKernel>(source, comparison, constant, mode, cancellationToken);
        }
    }

    /// <summary>Operators over integer batch streams.</summary>
    /// <param name="source">Input batches.</param>
    extension(IAsyncEnumerable<VectorBatch<long>> source)
    {
        /// <summary>Computes SUM, COUNT, MIN and MAX over every non-null logical row.</summary>
        /// <param name="mode">Implementation to use.</param>
        /// <param name="cancellationToken">Enumeration and processing cancellation.</param>
        /// <returns>Exact statistics.</returns>
        internal async ValueTask<Int64Reduction> AggregateAsync(VectorExecution mode, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(source);
            cancellationToken.ThrowIfCancellationRequested();
            var state = default(Int64Aggregate);
            var enumerator = source.GetAsyncEnumerator(cancellationToken);
            await using var cleanup = enumerator.ConfigureAwait(false);
            while (await enumerator.MoveNextAsync().ConfigureAwait(false))
            {
                cancellationToken.ThrowIfCancellationRequested();
                VectorOperators.Reduce(enumerator.Current, mode, ref state, cancellationToken);
            }

            return state.Result;
        }

        /// <summary>Keeps rows satisfying a comparison as selections over the borrowed columns.</summary>
        /// <param name="comparison">Comparison against the constant.</param>
        /// <param name="constant">Right operand.</param>
        /// <param name="mode">Implementation to use.</param>
        /// <param name="cancellationToken">Enumeration and processing cancellation.</param>
        /// <returns>One batch per input batch, possibly empty, with an owned selection.</returns>
        internal IAsyncEnumerable<VectorBatch<long>> Where(VectorComparison comparison, long constant, VectorExecution mode, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(source);
            return Filter<long, Int64VectorKernel>(source, comparison, constant, mode, cancellationToken);
        }
    }

    /// <summary>Filters each batch into an owned selection.</summary>
    /// <typeparam name="T">Element type.</typeparam>
    /// <typeparam name="TKernel">Typed kernels.</typeparam>
    /// <param name="source">Input batches.</param>
    /// <param name="comparison">Comparison against the constant.</param>
    /// <param name="constant">Right operand.</param>
    /// <param name="mode">Implementation to use.</param>
    /// <param name="cancellationToken">Enumeration and processing cancellation.</param>
    /// <returns>Filtered batches.</returns>
    private static async IAsyncEnumerable<VectorBatch<T>> Filter<T, TKernel>(
        IAsyncEnumerable<VectorBatch<T>> source,
        VectorComparison comparison,
        T constant,
        VectorExecution mode,
        [EnumeratorCancellation] CancellationToken cancellationToken)
        where T : unmanaged, INumber<T>
        where TKernel : IVectorKernel<T>
    {
        cancellationToken.ThrowIfCancellationRequested();
        var enumerator = source.GetAsyncEnumerator(cancellationToken);
        await using var cleanup = enumerator.ConfigureAwait(false);
        while (await enumerator.MoveNextAsync().ConfigureAwait(false))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var batch = enumerator.Current;
            var selected = new int[batch.Count];
            var count = VectorOperators.Filter<T, TKernel>(batch, comparison, constant, mode, selected, cancellationToken);
            yield return new(batch.Column, selected.AsMemory(0, count));
        }
    }
}
