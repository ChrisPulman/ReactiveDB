// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Runtime.CompilerServices;
using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Adapts declared SQL integer projections to the integer set batch kernels.</summary>
internal static class SqlIntegerSetBatch
{
    /// <summary>Combines typed rows while keeping the original output records.</summary>
    /// <param name="left">Aligned left operand.</param>
    /// <param name="right">Aligned right operand.</param>
    /// <param name="names">Integer output columns.</param>
    /// <param name="operation">Membership and duplicate policy.</param>
    /// <param name="comparer">SQL equality after a runtime type change.</param>
    /// <param name="token">Enumeration cancellation.</param>
    /// <returns>Original qualifying rows in encounter order.</returns>
    internal static async IAsyncEnumerable<Row> Execute(
        IAsyncEnumerable<Row> left,
        IAsyncEnumerable<Row> right,
        string[] names,
        IntegerSetOperation operation,
        IEqualityComparer<Row> comparer,
        [EnumeratorCancellation] CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using var buffers = new Buffers(names.Length);
        var state = new State(names, operation, comparer, buffers);
        var union = operation is IntegerSetOperation.Union or IntegerSetOperation.UnionAll;
        if (!union)
        {
            await foreach (var batch in Batches(right, names, (buffers, token)).ConfigureAwait(false))
            {
                state.AddRight(batch, token);
            }
        }

        await foreach (var batch in Batches(union ? left.Concat(right) : left, names, (buffers, token)).ConfigureAwait(false))
        {
            token.ThrowIfCancellationRequested();
            state.Select(batch);
            for (var row = 0; row < batch.Columns.Count; row++)
            {
                token.ThrowIfCancellationRequested();
                if (state.Accept(row))
                {
                    yield return buffers.Rows[row];
                }
            }
        }

        token.ThrowIfCancellationRequested();
    }

    /// <summary>Fills reusable columns and payloads, including the final partial batch.</summary>
    /// <param name="source">Operand rows.</param>
    /// <param name="names">Output column names.</param>
    /// <param name="input">Reusable storage and the caller's combined cancellation token.</param>
    /// <returns>Borrowed batches valid until the next move.</returns>
    private static async IAsyncEnumerable<(IntegerSetBatch Columns, bool Integers)> Batches(
        IAsyncEnumerable<Row> source,
        string[] names,
        (Buffers Buffers, CancellationToken Token) input)
    {
        var (buffers, token) = input;
        await using var cursor = source.GetAsyncEnumerator(token);
        while (true)
        {
            var count = 0;
            var integers = true;
            buffers.Reset();
            while (count < IntegerSetExtensions.Capacity && await cursor.MoveNextAsync().ConfigureAwait(false))
            {
                token.ThrowIfCancellationRequested();
                integers &= buffers.Fill(cursor.Current, names, count);
                count++;
            }

            token.ThrowIfCancellationRequested();
            if (count == 0)
            {
                yield break;
            }

            yield return (buffers.Columns(count), integers);
            Array.Clear(buffers.Rows);
            if (count < IntegerSetExtensions.Capacity)
            {
                yield break;
            }
        }
    }

    /// <summary>Keeps kernel membership and any promoted SQL comparison state together.</summary>
    /// <param name="names">Aligned column names.</param>
    /// <param name="operation">Membership and duplicate policy.</param>
    /// <param name="comparer">General SQL equality.</param>
    /// <param name="buffers">Borrowed payload and selection storage.</param>
    private sealed class State(string[] names, IntegerSetOperation operation, IEqualityComparer<Row> comparer, Buffers buffers)
    {
        /// <summary>Integer kernel state before promotion.</summary>
        private readonly IntegerSetProbe _probe = new(operation);

        /// <summary>General row state after a runtime type change.</summary>
        private SetKeyState<Row>? _fallback;

        /// <summary>Indexes one right operand batch.</summary>
        /// <param name="batch">Borrowed integer columns.</param>
        /// <param name="token">Enumeration cancellation.</param>
        internal void AddRight((IntegerSetBatch Columns, bool Integers) batch, CancellationToken token)
        {
            Bind(batch);
            for (var row = 0; row < batch.Columns.Count; row++)
            {
                token.ThrowIfCancellationRequested();
                if (_fallback is null)
                {
                    _probe.AddRight(batch.Columns, row);
                }
                else
                {
                    _fallback.AddRight(buffers.Rows[row]);
                }
            }
        }

        /// <summary>Selects integer rows before returning their original payloads.</summary>
        /// <param name="batch">Borrowed integer columns.</param>
        internal void Select((IntegerSetBatch Columns, bool Integers) batch)
        {
            Bind(batch);
            if (_fallback is null)
            {
                _ = _probe.Select(batch.Columns, 0, batch.Columns.Count, buffers.Selected);
            }
        }

        /// <summary>Reads a selected integer lane or consumes a promoted row.</summary>
        /// <param name="row">Logical row ordinal.</param>
        /// <returns>Whether to emit the original row.</returns>
        internal bool Accept(int row) => _fallback is not null
            ? _fallback.Accept(buffers.Rows[row])
            : (buffers.Selected[row / IntegerBatch.BitsPerWord] & (1UL << (row % IntegerBatch.BitsPerWord))) != 0;

        /// <summary>Transfers remaining counts before binding a general SQL value.</summary>
        /// <param name="batch">Next borrowed columns.</param>
        private void Bind((IntegerSetBatch Columns, bool Integers) batch)
        {
            if (_fallback is null && !batch.Integers)
            {
                _fallback = new(operation, comparer);
                foreach (var pair in _probe.RetainedCounts())
                {
                    _fallback.Counts.Add(PromotedRow(pair.Key), pair.Value);
                }
            }

            _probe.Bind(batch.Columns);
        }

        /// <summary>Creates an aligned row for a previously retained integer key.</summary>
        /// <param name="key">Integer keys with a distinct null sentinel.</param>
        /// <returns>The equivalent SQL row.</returns>
        private Dictionary<string, object?> PromotedRow(long[] key)
        {
            var row = new Dictionary<string, object?>(names.Length, StringComparer.OrdinalIgnoreCase);
            for (var column = 0; column < names.Length; column++)
            {
                row.Add(names[column], key[column] == long.MinValue ? null : (int)key[column]);
            }

            return row;
        }
    }

    /// <summary>Owns reusable pooled payload and column storage for one enumeration.</summary>
    private sealed class Buffers : IDisposable
    {
        /// <summary>Initializes a new instance of the <see cref="Buffers"/> class.</summary>
        /// <param name="width">Number of integer key columns.</param>
        internal Buffers(int width)
        {
            Rows = ArrayPool<Row>.Shared.Rent(IntegerSetExtensions.Capacity);
            Selected = ArrayPool<ulong>.Shared.Rent(IntegerSetExtensions.Capacity / IntegerBatch.BitsPerWord);
            Values = new int[width][];
            Masks = new ulong[width][];
            for (var column = 0; column < width; column++)
            {
                Values[column] = ArrayPool<int>.Shared.Rent(IntegerSetExtensions.Capacity);
                Masks[column] = ArrayPool<ulong>.Shared.Rent(IntegerSetExtensions.Capacity / IntegerBatch.BitsPerWord);
            }
        }

        /// <summary>Gets borrowed original row storage.</summary>
        internal Row[] Rows { get; }

        /// <summary>Gets borrowed integer column storage.</summary>
        internal int[][] Values { get; }

        /// <summary>Gets borrowed validity words.</summary>
        internal ulong[][] Masks { get; }

        /// <summary>Gets borrowed output selection words.</summary>
        internal ulong[] Selected { get; }

        /// <inheritdoc/>
        public void Dispose()
        {
            ArrayPool<Row>.Shared.Return(Rows, clearArray: true);
            ArrayPool<ulong>.Shared.Return(Selected);
            for (var column = 0; column < Values.Length; column++)
            {
                ArrayPool<int>.Shared.Return(Values[column]);
                ArrayPool<ulong>.Shared.Return(Masks[column]);
            }
        }

        /// <summary>Clears validity words before reusing borrowed columns.</summary>
        internal void Reset()
        {
            foreach (var mask in Masks)
            {
                Array.Clear(mask);
            }
        }

        /// <summary>Writes one row into the reusable integer columns.</summary>
        /// <param name="row">Original SQL row.</param>
        /// <param name="names">Aligned column names.</param>
        /// <param name="index">Logical row ordinal.</param>
        /// <returns>Whether every value is an integer or null.</returns>
        internal bool Fill(Row row, string[] names, int index)
        {
            Rows[index] = row;
            var integers = true;
            for (var column = 0; column < names.Length; column++)
            {
                var value = row[names[column]];
                if (value is int integer)
                {
                    Values[column][index] = integer;
                    Masks[column][index / IntegerBatch.BitsPerWord] |= 1UL << (index % IntegerBatch.BitsPerWord);
                }
                else if (value is not null)
                {
                    integers = false;
                }
            }

            return integers;
        }

        /// <summary>Describes populated borrowed columns for the next kernel call.</summary>
        /// <param name="count">Populated row count.</param>
        /// <returns>A batch valid until the next refill.</returns>
        internal IntegerSetBatch Columns(int count)
        {
            var columns = new IntegerBatch[Values.Length];
            for (var column = 0; column < columns.Length; column++)
            {
                columns[column] = new(Values[column].AsMemory(0, count), Masks[column], null);
            }

            return new(columns);
        }
    }
}
