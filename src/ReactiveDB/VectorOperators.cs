// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB;

/// <summary>Batch filter and aggregate operators with a scalar reference path and an encoding-aware vector path.</summary>
/// <remarks>Both paths check cancellation before every chunk of <see cref="VectorKernels.ChunkLength"/> logical rows and never allocate.</remarks>
internal static class VectorOperators
{
    /// <summary>Divisor of the paired-terms arithmetic series formula.</summary>
    private const int Halves = 2;

    /// <summary>Selects the physical indices of rows whose value satisfies a comparison, preserving logical order and repeats.</summary>
    /// <typeparam name="T">Element type.</typeparam>
    /// <typeparam name="TKernel">Typed kernels.</typeparam>
    /// <param name="batch">Input batch.</param>
    /// <param name="comparison">Comparison against the constant; null rows never match.</param>
    /// <param name="constant">Right operand.</param>
    /// <param name="mode">Implementation to use.</param>
    /// <param name="destination">Receives selected physical indices; must hold every logical row.</param>
    /// <param name="cancellationToken">Processing cancellation.</param>
    /// <returns>Number of selected rows.</returns>
    internal static int Filter<T, TKernel>(in VectorBatch<T> batch, VectorComparison comparison, T constant, VectorExecution mode, Span<int> destination, CancellationToken cancellationToken)
        where T : unmanaged, INumber<T>
        where TKernel : IVectorKernel<T>
    {
        VectorKernels.CheckFilter(comparison, batch.Count, destination);
        if (mode == VectorExecution.Scalar)
        {
            return ScalarFilter<T, TKernel>(batch, comparison, constant, destination, cancellationToken);
        }

        var column = batch.Column;
        return column.Encoding switch
        {
            VectorEncoding.Constant => ConstantFilter<T, TKernel>(batch, comparison, constant, destination, cancellationToken),
            VectorEncoding.Dictionary when column.Values.Length <= VectorKernels.DictionaryFilterLimit =>
                DictionaryFilter<T, TKernel>(batch, comparison, constant, destination, cancellationToken),
            VectorEncoding.Flat when batch.Selection is null => FlatFilter<T, TKernel>(batch, comparison, constant, destination, cancellationToken),
            _ => GatherFilter<T, TKernel>(batch, comparison, constant, destination, cancellationToken),
        };
    }

    /// <summary>Accumulates the non-null logical rows of an integer batch.</summary>
    /// <param name="batch">Input batch.</param>
    /// <param name="mode">Implementation to use.</param>
    /// <param name="state">Running aggregate.</param>
    /// <param name="cancellationToken">Processing cancellation.</param>
    internal static void Reduce(in VectorBatch<long> batch, VectorExecution mode, ref Int64Aggregate state, CancellationToken cancellationToken)
    {
        var column = batch.Column;
        var count = batch.Count;
        if (mode == VectorExecution.Scalar)
        {
            for (var row = 0; row < count; row++)
            {
                CheckChunk(row, cancellationToken);
                if (batch.TryRead(row, out var value))
                {
                    state.Add(value);
                }
            }

            return;
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (ReduceClosedForm(batch, ref state))
        {
            return;
        }

        if (column.Encoding == VectorEncoding.Flat && batch.Selection is null)
        {
            var values = column.Values.Span;
            var validity = column.Validity is { } mask ? mask.Span : [];
            for (var start = 0; start < count; start += VectorKernels.ChunkLength)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var length = Math.Min(VectorKernels.ChunkLength, count - start);
                Int64VectorKernel.Reduce(values.Slice(start, length), Slice(validity, start, length), ref state);
            }

            return;
        }

        Span<long> lanes = stackalloc long[VectorKernels.ChunkLength];
        Span<ulong> valid = stackalloc ulong[VectorKernels.ChunkWords];
        for (var start = 0; start < count; start += VectorKernels.ChunkLength)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var length = VectorKernels.Gather(batch, start, lanes, valid);
            Int64VectorKernel.Reduce(lanes[..length], valid, ref state);
        }
    }

    /// <summary>Accumulates the non-null logical rows of a double batch.</summary>
    /// <param name="batch">Input batch.</param>
    /// <param name="mode">Implementation to use.</param>
    /// <param name="state">Running aggregate.</param>
    /// <param name="cancellationToken">Processing cancellation.</param>
    internal static void Reduce(in VectorBatch<double> batch, VectorExecution mode, ref DoubleAggregate state, CancellationToken cancellationToken)
    {
        var column = batch.Column;
        var count = batch.Count;
        if (mode == VectorExecution.Scalar)
        {
            for (var row = 0; row < count; row++)
            {
                CheckChunk(row, cancellationToken);
                if (batch.TryRead(row, out var value))
                {
                    state.Add(value);
                }
            }

            return;
        }

        if (column.Encoding == VectorEncoding.Flat && batch.Selection is null)
        {
            var values = column.Values.Span;
            var validity = column.Validity is { } mask ? mask.Span : [];
            for (var start = 0; start < count; start += VectorKernels.ChunkLength)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var length = Math.Min(VectorKernels.ChunkLength, count - start);
                DoubleVectorKernel.Reduce(values.Slice(start, length), Slice(validity, start, length), ref state);
            }

            return;
        }

        Span<double> lanes = stackalloc double[VectorKernels.ChunkLength];
        Span<ulong> valid = stackalloc ulong[VectorKernels.ChunkWords];
        for (var start = 0; start < count; start += VectorKernels.ChunkLength)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var length = VectorKernels.Gather(batch, start, lanes, valid);
            DoubleVectorKernel.Reduce(lanes[..length], valid, ref state);
        }
    }

    /// <summary>Checks cancellation at the first row of every chunk.</summary>
    /// <param name="row">Logical row.</param>
    /// <param name="cancellationToken">Processing cancellation.</param>
    internal static void CheckChunk(int row, CancellationToken cancellationToken)
    {
        if (row % VectorKernels.ChunkLength == 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
        }
    }

    /// <summary>Reduces constant and unselected sequence columns without visiting rows.</summary>
    /// <param name="batch">Input batch.</param>
    /// <param name="state">Running aggregate.</param>
    /// <returns><see langword="true"/> when the batch was reduced.</returns>
    private static bool ReduceClosedForm(in VectorBatch<long> batch, ref Int64Aggregate state)
    {
        var column = batch.Column;
        var count = batch.Count;
        if (column.Encoding == VectorEncoding.Constant)
        {
            state.Merge((Int128)column.Start * count, column.NullConstant ? 0 : count, column.Start, column.Start);
            return true;
        }

        if (column.Encoding != VectorEncoding.Sequence || batch.Selection is not null)
        {
            return false;
        }

        var last = unchecked(column.Start + (column.Step * Math.Max(0, count - 1)));
        state.Merge((((Int128)column.Start + last) * count) / Halves, count, Math.Min(column.Start, last), Math.Max(column.Start, last));
        return true;
    }

    /// <summary>Slices the validity words of an aligned chunk.</summary>
    /// <param name="validity">Column validity, or empty when every row is valid.</param>
    /// <param name="start">First row, a multiple of the chunk length.</param>
    /// <param name="length">Rows in the chunk.</param>
    /// <returns>The chunk's validity words, or empty.</returns>
    private static ReadOnlySpan<ulong> Slice(ReadOnlySpan<ulong> validity, int start, int length) => validity.IsEmpty
        ? validity
        : validity.Slice(start / VectorColumns.BitsPerWord, (length + VectorColumns.BitsPerWord - 1) / VectorColumns.BitsPerWord);

    /// <summary>Reference filter reading one logical row at a time.</summary>
    /// <typeparam name="T">Element type.</typeparam>
    /// <typeparam name="TKernel">Typed kernels.</typeparam>
    /// <param name="batch">Input batch.</param>
    /// <param name="comparison">Validated comparison.</param>
    /// <param name="constant">Right operand.</param>
    /// <param name="destination">Selected physical indices.</param>
    /// <param name="cancellationToken">Processing cancellation.</param>
    /// <returns>Number of selected rows.</returns>
    private static int ScalarFilter<T, TKernel>(in VectorBatch<T> batch, VectorComparison comparison, T constant, Span<int> destination, CancellationToken cancellationToken)
        where T : unmanaged, INumber<T>
        where TKernel : IVectorKernel<T>
    {
        var written = 0;
        for (var row = 0; row < batch.Count; row++)
        {
            CheckChunk(row, cancellationToken);
            if (!batch.TryRead(row, out var value) || !VectorKernels.Matches(TKernel.Order(value, constant), comparison))
            {
                continue;
            }

            destination[written] = batch.Physical(row);
            written++;
        }

        return written;
    }

    /// <summary>Evaluates a constant column once.</summary>
    /// <typeparam name="T">Element type.</typeparam>
    /// <typeparam name="TKernel">Typed kernels.</typeparam>
    /// <param name="batch">Input batch.</param>
    /// <param name="comparison">Validated comparison.</param>
    /// <param name="constant">Right operand.</param>
    /// <param name="destination">Selected physical indices.</param>
    /// <param name="cancellationToken">Processing cancellation.</param>
    /// <returns>Number of selected rows.</returns>
    private static int ConstantFilter<T, TKernel>(in VectorBatch<T> batch, VectorComparison comparison, T constant, Span<int> destination, CancellationToken cancellationToken)
        where T : unmanaged, INumber<T>
        where TKernel : IVectorKernel<T>
    {
        cancellationToken.ThrowIfCancellationRequested();
        var column = batch.Column;
        if (column.NullConstant || !VectorKernels.Matches(TKernel.Order(column.Start, constant), comparison))
        {
            return 0;
        }

        for (var row = 0; row < batch.Count; row++)
        {
            CheckChunk(row, cancellationToken);
            destination[row] = batch.Physical(row);
        }

        return batch.Count;
    }

    /// <summary>Evaluates each dictionary entry once, then maps row codes.</summary>
    /// <typeparam name="T">Element type.</typeparam>
    /// <typeparam name="TKernel">Typed kernels.</typeparam>
    /// <param name="batch">Input batch.</param>
    /// <param name="comparison">Validated comparison.</param>
    /// <param name="constant">Right operand.</param>
    /// <param name="destination">Selected physical indices.</param>
    /// <param name="cancellationToken">Processing cancellation.</param>
    /// <returns>Number of selected rows.</returns>
    private static int DictionaryFilter<T, TKernel>(in VectorBatch<T> batch, VectorComparison comparison, T constant, Span<int> destination, CancellationToken cancellationToken)
        where T : unmanaged, INumber<T>
        where TKernel : IVectorKernel<T>
    {
        cancellationToken.ThrowIfCancellationRequested();
        var column = batch.Column;
        Span<ulong> entries = stackalloc ulong[VectorKernels.DictionaryFilterLimit / VectorColumns.BitsPerWord];
        TKernel.Compare(column.Values.Span, [], comparison, constant, entries);
        var codes = column.Codes.Span;
        var written = 0;
        for (var row = 0; row < batch.Count; row++)
        {
            CheckChunk(row, cancellationToken);
            var physical = batch.Physical(row);
            if (!column.IsValid(physical) || !VectorKernels.IsValid(entries, codes[physical]))
            {
                continue;
            }

            destination[written] = physical;
            written++;
        }

        return written;
    }

    /// <summary>Compares unselected flat values in place.</summary>
    /// <typeparam name="T">Element type.</typeparam>
    /// <typeparam name="TKernel">Typed kernels.</typeparam>
    /// <param name="batch">Input batch.</param>
    /// <param name="comparison">Validated comparison.</param>
    /// <param name="constant">Right operand.</param>
    /// <param name="destination">Selected physical indices.</param>
    /// <param name="cancellationToken">Processing cancellation.</param>
    /// <returns>Number of selected rows.</returns>
    private static int FlatFilter<T, TKernel>(in VectorBatch<T> batch, VectorComparison comparison, T constant, Span<int> destination, CancellationToken cancellationToken)
        where T : unmanaged, INumber<T>
        where TKernel : IVectorKernel<T>
    {
        var column = batch.Column;
        var values = column.Values.Span;
        var validity = column.Validity is { } mask ? mask.Span : [];
        Span<ulong> matches = stackalloc ulong[VectorKernels.ChunkWords];
        var written = 0;
        for (var start = 0; start < batch.Count; start += VectorKernels.ChunkLength)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var length = Math.Min(VectorKernels.ChunkLength, batch.Count - start);
            TKernel.Compare(values.Slice(start, length), Slice(validity, start, length), comparison, constant, matches);
            written = VectorKernels.Emit(batch, start, matches, destination, written);
        }

        return written;
    }

    /// <summary>Gathers selected or encoded rows into lanes, then compares them.</summary>
    /// <typeparam name="T">Element type.</typeparam>
    /// <typeparam name="TKernel">Typed kernels.</typeparam>
    /// <param name="batch">Input batch.</param>
    /// <param name="comparison">Validated comparison.</param>
    /// <param name="constant">Right operand.</param>
    /// <param name="destination">Selected physical indices.</param>
    /// <param name="cancellationToken">Processing cancellation.</param>
    /// <returns>Number of selected rows.</returns>
    private static int GatherFilter<T, TKernel>(in VectorBatch<T> batch, VectorComparison comparison, T constant, Span<int> destination, CancellationToken cancellationToken)
        where T : unmanaged, INumber<T>
        where TKernel : IVectorKernel<T>
    {
        Span<T> lanes = stackalloc T[VectorKernels.ChunkLength];
        Span<ulong> valid = stackalloc ulong[VectorKernels.ChunkWords];
        Span<ulong> matches = stackalloc ulong[VectorKernels.ChunkWords];
        var written = 0;
        for (var start = 0; start < batch.Count; start += VectorKernels.ChunkLength)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var length = VectorKernels.Gather(batch, start, lanes, valid);
            TKernel.Compare(lanes[..length], valid, comparison, constant, matches);
            written = VectorKernels.Emit(batch, start, matches, destination, written);
        }

        return written;
    }
}
