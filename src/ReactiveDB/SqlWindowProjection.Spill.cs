// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>External window ordering and partition evaluation for bounded statements.</summary>
internal sealed partial class SqlWindowProjection<T>
{
    /// <summary>Maximum size of an output spill block.</summary>
    private const int WindowBlockBytes = 64 * 1024;

    /// <summary>Share of the account available to a retained partition while reading the sorted run.</summary>
    private const int PartitionBudgetDivisor = 4;

    /// <summary>Share of the account available to a packed output block.</summary>
    private const int BlockBudgetDivisor = 32;

    /// <summary>Allowance for each result slot, scalar value, and frame's working arrays.</summary>
    private const int SlotCharge = 64;

    /// <summary>Allowances for the retained output writer and its read block.</summary>
    private const int BufferedBlocks = 2;

    /// <summary>EXPLAIN label for fixed integer windows evaluated using batches.</summary>
    private const string IntegerSpillPath = "integer-batch-spill";

    /// <summary>Gets the selected path, given a finite memory budget.</summary>
    /// <param name="volatileProjection">Whether evaluation uses nonrepeatable expressions.</param>
    /// <returns>Physical window path.</returns>
    internal string SpillPath(bool volatileProjection)
    {
        if (volatileProjection || _sort is not null || _windows.Count != 1 || !SpillSource())
        {
            return "memory-limit-error";
        }

        var window = SingleWindow();
        if (!window.SupportsSpill)
        {
            return "memory-limit-error";
        }

        return SqlVectorization.Enabled && window.SupportsInteger ? IntegerSpillPath : "partition-spill";
    }

    /// <summary>Orders the input by window keys, completes whole partitions, and restores output order.</summary>
    /// <param name="source">Original source.</param>
    /// <param name="filter">Input predicate.</param>
    /// <param name="path">Bound physical path.</param>
    /// <param name="page">Requested ordering, page and the caller's combined cancellation token.</param>
    /// <param name="grouped">Whether the input consists of fixed-layout group outputs.</param>
    /// <returns>Qualified output rows in stable order.</returns>
    /// <exception cref="InvalidOperationException">The plan or its working state exceeds the configured budget.</exception>
    internal async IAsyncEnumerable<Row> EvaluateSpilled(
        IAsyncEnumerable<T> source,
        Func<T, bool?>? filter,
        string path,
        (SqlOrder[] Order, int Offset, int Limit, bool WithTies, CancellationToken Token) page,
        bool grouped)
    {
        var token = page.Token;
        var resources = SqlStatementLimits.Resources!;
        var window = SingleWindow();
        var payload = new SpillPayload(grouped);
        var rowLimit = SqlStatementLimits.Active.BufferRows;
        var input = new SqlExternalSort(resources, window.SpillOrder(), rowLimit, packed: true);
        var sorted = input.PageAsync(SpillInput(source, filter, window, (payload, token)), 0, int.MaxValue, false, token);
        var blockBytes = (int)Math.Min(WindowBlockBytes, resources.MemoryBudgetBytes / BlockBudgetDivisor);
        await using var cursor = sorted.GetAsyncEnumerator(token);
        if (!await cursor.MoveNextAsync().ConfigureAwait(false))
        {
            yield break;
        }

        var workspace = (long)BufferedBlocks * blockBytes;
        ReserveWindow(resources, workspace);
        try
        {
            using var output = new SqlPackedSpill(resources, blockBytes);
            await SpoolPartitions(cursor, window, path == IntegerSpillPath, resources, (output, page.Order, payload), token).ConfigureAwait(false);
            var sorter = new SqlExternalSort(resources, page.Order, rowLimit, packed: true);
            await foreach (var row in sorter.PageAsync(output.Read(token).ToAsyncEnumerable(), page.Offset, page.Limit, page.WithTies, token).ConfigureAwait(false))
            {
                yield return (Dictionary<string, object?>)row.Payload!;
            }
        }
        finally
        {
            resources.Release(workspace);
        }
    }

    /// <summary>Reserves working space under the shared query account.</summary>
    /// <param name="resources">Owning query.</param>
    /// <param name="bytes">Required space.</param>
    /// <exception cref="InvalidOperationException">The space is unavailable.</exception>
    private static void ReserveWindow(SqlQueryResources resources, long bytes)
    {
        if (!resources.TryReserve(bytes))
        {
            throw new InvalidOperationException("Window workspace exceeds the query_memory_bytes limit.");
        }
    }

    /// <summary>Checks the source row shapes with a lossless encoding and exact type restoration.</summary>
    /// <returns>Whether the source has a supported representation.</returns>
    private static bool SpillSource() => typeof(T) == typeof(SqlRecord) || typeof(T) == typeof(long)
        || typeof(T) == typeof(Row) || typeof(T) == typeof(Dictionary<string, object?>);

    /// <summary>Returns the sole ordering selected during binding.</summary>
    /// <returns>Bound window.</returns>
    private SqlWindow<T> SingleWindow()
    {
        using var windows = _windows.Values.GetEnumerator();
        _ = windows.MoveNext();
        return windows.Current;
    }

    /// <summary>Writes complete partitions while retaining only one at a time.</summary>
    /// <param name="cursor">Sorted input, positioned on the first row.</param>
    /// <param name="window">Bound window.</param>
    /// <param name="integer">Whether to use the integer kernel.</param>
    /// <param name="resources">Shared byte account.</param>
    /// <param name="output">Destination and final order policies.</param>
    /// <param name="token">Query cancellation.</param>
    /// <returns>Partition processing completion.</returns>
    /// <exception cref="InvalidOperationException">A partition exceeds the available byte limit.</exception>
    private async ValueTask SpoolPartitions(
        IAsyncEnumerator<SqlSortEntry> cursor,
        SqlWindow<T> window,
        bool integer,
        SqlQueryResources resources,
        (SqlPackedSpill Spill, SqlOrder[] Order, SpillPayload Payload) output,
        CancellationToken token)
    {
        var partition = new List<SqlSortEntry>();
        long reserved = 0;
        try
        {
            do
            {
                var row = cursor.Current;
                if (partition.Count != 0 && !window.SamePartition(partition[0].Keys, row.Keys))
                {
                    WritePartition(partition, window, integer, output, token);
                    partition = [];
                    resources.Release(reserved);
                    reserved = 0;
                }

                var charge = SqlSortEntryCodec.EstimateCharge(SqlSortEntryCodec.GetEncodedSize(row))
                    + (SlotCharge * (1L + _names.Length + _hidden.Count + _clauseHidden.Count + window.OrdinalIndexes));
                if (charge > (resources.MemoryBudgetBytes / PartitionBudgetDivisor) - reserved)
                {
                    throw new InvalidOperationException("Window partition exceeds the query_memory_bytes limit.");
                }

                ReserveWindow(resources, charge);
                reserved += charge;
                partition.Add(row);
            }
            while (await cursor.MoveNextAsync().ConfigureAwait(false));

            WritePartition(partition, window, integer, output, token);
        }
        finally
        {
            resources.Release(reserved);
        }
    }

    /// <summary>Prepares the original row, its keys, and pre-window projection in scan order.</summary>
    /// <param name="source">Input rows.</param>
    /// <param name="filter">Input predicate.</param>
    /// <param name="window">Bound window.</param>
    /// <param name="input">Source row representation and the caller's combined cancellation token.</param>
    /// <returns>Spill entries with stable source positions.</returns>
    private async IAsyncEnumerable<SqlSortEntry> SpillInput(
        IAsyncEnumerable<T> source,
        Func<T, bool?>? filter,
        SqlWindow<T> window,
        (SpillPayload Payload, CancellationToken Token) input)
    {
        var (payload, token) = input;
        long position = 0;
        await foreach (var row in source.WithCancellation(token).ConfigureAwait(false))
        {
            token.ThrowIfCancellationRequested();
            if (filter is not null && filter(row) != true)
            {
                continue;
            }

            var values = new object?[_names.Length];
            for (var i = 0; i < _names.Length; i++)
            {
                values[i] = _readers[i]?.Invoke(row);
            }

            yield return new(position, window.SpillKeys(row), new object?[] { payload.Pack(row), values });
            position++;
        }
    }

    /// <summary>Evaluates all positions before starting the next partition.</summary>
    /// <param name="partition">Ordered partition entries.</param>
    /// <param name="window">Bound window.</param>
    /// <param name="integer">Whether to run the integer batch kernel.</param>
    /// <param name="output">Packed output, final order and source row representation.</param>
    /// <param name="token">Evaluation cancellation.</param>
    private void WritePartition(
        List<SqlSortEntry> partition,
        SqlWindow<T> window,
        bool integer,
        (SqlPackedSpill Spill, SqlOrder[] Order, SpillPayload Payload) output,
        CancellationToken token)
    {
        var rows = new List<T>(partition.Count);
        var results = new List<Dictionary<string, object?>>(partition.Count);
        var keys = new List<object?[]>(partition.Count);
        foreach (var entry in partition)
        {
            token.ThrowIfCancellationRequested();
            var payload = (object?[])entry.Payload!;
            rows.Add(output.Payload.Unpack(payload[0]));
            keys.Add(entry.Keys);
            var values = (object?[])payload[1]!;
            var result = new Dictionary<string, object?>(_names.Length + _hidden.Count, StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < _names.Length; i++)
            {
                result.Add(_names[i], values[i]);
            }

            results.Add(result);
        }

        window.ApplySpilled(rows, results, keys, integer, token);
        Project(rows, results, token);
        for (var i = 0; i < results.Count; i++)
        {
            token.ThrowIfCancellationRequested();
            var result = results[i];
            if (_qualify is not null && _qualify((rows[i], result)) != true)
            {
                continue;
            }

            var final = new object?[output.Order.Length];
            for (var key = 0; key < output.Order.Length; key++)
            {
                final[key] = output.Order[key].Validate(result[output.Order[key].Name]);
            }

            CleanClauseWindows(result);
            output.Spill.Append(new(partition[i].Position, final, result), token);
        }
    }

    /// <summary>Shares the fixed names of grouped rows across packed spill entries.</summary>
    /// <param name="grouped">Whether all rows are dictionaries from the same group projection.</param>
    private sealed class SpillPayload(bool grouped)
    {
        /// <summary>Grouped output columns in the shared wire order.</summary>
        private string[]? _columns;

        /// <summary>Encodes a source row, omitting repeated column names from grouped inputs.</summary>
        /// <param name="row">Source row.</param>
        /// <returns>Row or its values in shared column order.</returns>
        internal object? Pack(T row)
        {
            if (!grouped)
            {
                return row;
            }

            var dictionary = (Dictionary<string, object?>)(object)row!;
            _columns ??= [.. dictionary.Keys];
            var values = new object?[_columns.Length];
            for (var i = 0; i < values.Length; i++)
            {
                values[i] = dictionary[_columns[i]];
            }

            return values;
        }

        /// <summary>Restores a row with the original source type.</summary>
        /// <param name="value">Decoded payload.</param>
        /// <returns>Source row for bound accessors.</returns>
        internal T Unpack(object? value)
        {
            if (_columns is not { } columns)
            {
                return (T)value!;
            }

            var values = (object?[])value!;
            var row = new Dictionary<string, object?>(columns.Length, StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < columns.Length; i++)
            {
                row.Add(columns[i], values[i]);
            }

            return (T)(object)row;
        }
    }
}
