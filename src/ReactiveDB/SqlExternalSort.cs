// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Builds stable bounded runs and merges at most two runs at a time.</summary>
/// <param name="resources">Query-owned memory and spill account.</param>
/// <param name="order">Bound SQL order terms.</param>
/// <param name="rowLimit">Maximum matching row positions accepted by the sort.</param>
/// <param name="mergeInputsReady">Optional observer after both merge inputs have been decoded.</param>
/// <param name="packed">Whether to pack multiple encoded rows into a run block.</param>
internal sealed class SqlExternalSort(SqlQueryResources resources, SqlOrder[] order, int rowLimit, Action? mergeInputsReady = null, bool packed = false)
{
    /// <summary>Keep half the budget free for the pending row and run I/O.</summary>
    private const int RunBudgetDivisor = 2;

    /// <summary>Ensure single entries leave room for all merge workspaces.</summary>
    private const int EntryBudgetDivisor = 8;

    /// <summary>Accounts for two decoded rows and transient reading and writing.</summary>
    private const int MergeSlots = 4;

    /// <summary>Accounts for the page head, boundary and decoding frame.</summary>
    private const int PageSlots = 3;

    /// <summary>Number of maximal records that may fit into a packed block.</summary>
    private const int PackedRows = 4;

    /// <summary>One run at each level of the binary merge tree.</summary>
    private readonly List<Run?> _runs = [];

    /// <summary>Rows of the current in-memory run.</summary>
    private List<SqlSortEntry> _rows = [];

    /// <summary>Bytes reserved for the current run, including its largest encoded row.</summary>
    private long _reserved;

    /// <summary>Estimated bytes for the largest row in the current run.</summary>
    private long _largest;

    /// <summary>Largest encoded row in the current run.</summary>
    private int _maxBlock;

    /// <summary>Enumerates the ordered page and releases all owned work on every exit.</summary>
    /// <param name="source">Candidate rows with evaluated ordering keys.</param>
    /// <param name="offset">Number of sorted rows to skip.</param>
    /// <param name="limit">Number of sorted rows requested.</param>
    /// <param name="withTies">Whether to include boundary peers.</param>
    /// <param name="token">Statement and enumeration cancellation.</param>
    /// <returns>Requested stable page.</returns>
    internal async IAsyncEnumerable<SqlSortEntry> PageAsync(
        IAsyncEnumerable<SqlSortEntry> source,
        int offset,
        int limit,
        bool withTies,
        [EnumeratorCancellation] CancellationToken token)
    {
        try
        {
            await PrepareAsync(source, token).ConfigureAwait(false);
            using var run = Collapse(token);
            var reserved = run is null ? 0 : PageSlots * run.Largest;
            Reserve(reserved);
            try
            {
                var rows = run is null ? _rows : run.Read(token);
                long index = 0;
                SqlSortEntry boundary = default;
                foreach (var row in rows)
                {
                    token.ThrowIfCancellationRequested();
                    var pageIndex = index - offset;
                    index++;
                    if (pageIndex < 0)
                    {
                        continue;
                    }

                    if (pageIndex >= limit && (!withTies || CompareKeys(boundary, row) != 0))
                    {
                        break;
                    }

                    boundary = row;
                    yield return row;
                }
            }
            finally
            {
                resources.Release(reserved);
            }
        }
        finally
        {
            ReleaseRows();
            foreach (var run in _runs)
            {
                run?.Dispose();
            }
        }
    }

    /// <summary>Decodes one checked frame at a time.</summary>
    /// <param name="file">Spill run to read from its current position.</param>
    /// <param name="token">Read cancellation.</param>
    /// <returns>Decoded entries in run order.</returns>
    private static IEnumerable<SqlSortEntry> ReadUnpacked(SqlSpillFile file, CancellationToken token)
    {
        while (file.ReadBlock(token) is { } block)
        {
            yield return SqlSortEntryCodec.Decode(block);
        }
    }

    /// <summary>Scans rows and spills older runs before the next reservation would overflow.</summary>
    /// <param name="source">Candidate rows with evaluated keys.</param>
    /// <param name="token">Scan, sort and write cancellation.</param>
    /// <returns>Completion after sorting or building runs.</returns>
    /// <exception cref="InvalidOperationException">A configured row or byte limit would be exceeded.</exception>
    private async ValueTask PrepareAsync(IAsyncEnumerable<SqlSortEntry> source, CancellationToken token)
    {
        long count = 0;
        await using var cursor = source.GetAsyncEnumerator(token);
        while (await cursor.MoveNextAsync().ConfigureAwait(false))
        {
            var row = cursor.Current;
            token.ThrowIfCancellationRequested();
            count++;
            if (count > rowLimit)
            {
                throw new InvalidOperationException("Query operator exceeded buffer_max_rows.");
            }

            var block = SqlSortEntryCodec.GetEncodedSize(row);
            var charge = SqlSortEntryCodec.EstimateCharge(block);
            if (charge > resources.MemoryBudgetBytes / EntryBudgetDivisor)
            {
                throw new InvalidOperationException("Sort row exceeds the query_memory_bytes limit for a merge input.");
            }

            Reserve(charge);
            try
            {
                // Other operators can hold workspaces while this run is being built.
                var available = resources.AvailableMemoryBytes + _reserved + charge;
                if (charge > (available / RunBudgetDivisor) - _reserved)
                {
                    await Task.Run(() => Flush(token), token).ConfigureAwait(false);
                }

                _rows.Add(row);
                _reserved += charge;
                _largest = Math.Max(_largest, charge);
                _maxBlock = Math.Max(_maxBlock, block);
            }
            catch
            {
                resources.Release(charge);
                throw;
            }
        }

        if (_runs.Count == 0)
        {
            await AsyncWork.SortAsync(_rows, Compare, token).ConfigureAwait(false);
        }
        else
        {
            await Task.Run(() => Flush(token), token).ConfigureAwait(false);
        }
    }

    /// <summary>Writes a new run, then folds it into consecutive occupied levels.</summary>
    /// <param name="token">Sort and merge cancellation.</param>
    private void Flush(CancellationToken token)
    {
        AsyncWork.Sort(_rows, Compare, token);
        var next = (Run?)Write(_rows, _largest, _maxBlock, token);
        try
        {
            ReleaseRows();
            for (var level = 0; level < _runs.Count; level++)
            {
                var previous = _runs[level];
                if (previous is null)
                {
                    _runs[level] = next;
                    next = null;
                    return;
                }

                // On failure the finally block still owns the input through next.
                var input = next!;
                next = Merge(previous, input, token);
                input.Dispose();
                previous.Dispose();
                _runs[level] = null;
            }

            _runs.Add(next);
            next = null;
        }
        finally
        {
            next?.Dispose();
        }
    }

    /// <summary>Merges the remaining levels before output starts.</summary>
    /// <param name="token">Merge cancellation.</param>
    /// <returns>Owned final run if the sort spilled.</returns>
    private Run? Collapse(CancellationToken token)
    {
        var first = _runs.FindIndex(static run => run is not null);
        if (first < 0)
        {
            return null;
        }

        for (var level = first + 1; level < _runs.Count; level++)
        {
            if (_runs[level] is not { } next)
            {
                continue;
            }

            var previous = _runs[first]!;
            _runs[first] = Merge(next, previous, token);
            previous.Dispose();
            next.Dispose();
            _runs[level] = null;
        }

        var result = _runs[first];
        _runs[first] = null;
        return result;
    }

    /// <summary>Reserves the two heads, an output frame and transient decoding workspace.</summary>
    /// <param name="left">First sorted run.</param>
    /// <param name="right">Second sorted run.</param>
    /// <param name="token">Merge cancellation.</param>
    /// <returns>Owned run containing both inputs in order.</returns>
    private Run Merge(Run left, Run right, CancellationToken token)
    {
        var largest = Math.Max(left.Largest, right.Largest);
        var reserve = MergeSlots * largest;
        Reserve(reserve);
        try
        {
            return Write(MergeRows(left, right, token), largest, Math.Max(left.MaxBlock, right.MaxBlock), token);
        }
        finally
        {
            resources.Release(reserve);
        }
    }

    /// <summary>Streams the smaller current entry, preserving input position for equal keys.</summary>
    /// <param name="left">First sorted run.</param>
    /// <param name="right">Second sorted run.</param>
    /// <param name="token">Merge cancellation.</param>
    /// <returns>Merged entries in SQL order.</returns>
    private IEnumerable<SqlSortEntry> MergeRows(Run left, Run right, CancellationToken token)
    {
        using var first = left.Read(token).GetEnumerator();
        using var second = right.Read(token).GetEnumerator();
        var a = first.MoveNext();
        var b = second.MoveNext();
        mergeInputsReady?.Invoke();
        while (a || b)
        {
            if (!b || (a && Compare(first.Current, second.Current) <= 0))
            {
                yield return first.Current;
                a = first.MoveNext();
            }
            else
            {
                yield return second.Current;
                b = second.MoveNext();
            }
        }
    }

    /// <summary>Writes a bounded run in the selected spill format.</summary>
    /// <param name="rows">Sorted entries.</param>
    /// <param name="largest">Largest row's estimated memory charge.</param>
    /// <param name="maxBlock">Largest encoded row.</param>
    /// <param name="token">Write cancellation.</param>
    /// <returns>Owned, validated run ready for reading.</returns>
    private Run Write(IEnumerable<SqlSortEntry> rows, long largest, int maxBlock, CancellationToken token)
    {
        Reserve(largest);
        try
        {
            return packed ? WritePacked(rows, largest, maxBlock, token) : WriteUnpacked(rows, largest, maxBlock, token);
        }
        finally
        {
            resources.Release(largest);
        }
    }

    /// <summary>Writes multiple encoded rows in each run block using the reserved output workspace.</summary>
    /// <param name="rows">Sorted entries.</param>
    /// <param name="largest">Largest estimated row charge.</param>
    /// <param name="maxBlock">Largest encoded entry.</param>
    /// <param name="token">Write cancellation.</param>
    /// <returns>Owned run.</returns>
    private Run WritePacked(IEnumerable<SqlSortEntry> rows, long largest, int maxBlock, CancellationToken token)
    {
        var file = new SqlPackedSpill(resources, checked(PackedRows * (maxBlock + sizeof(int))));
        try
        {
            foreach (var row in rows)
            {
                file.Append(row, token);
            }

            file.Seal(token);
            return new(file, file.Read, largest, maxBlock);
        }
        catch
        {
            file.Dispose();
            throw;
        }
    }

    /// <summary>Writes a run with one entry per spill frame.</summary>
    /// <param name="rows">Sorted entries.</param>
    /// <param name="largest">Largest estimated row charge.</param>
    /// <param name="maxBlock">Largest encoded entry.</param>
    /// <param name="token">Write cancellation.</param>
    /// <returns>Owned run.</returns>
    private Run WriteUnpacked(IEnumerable<SqlSortEntry> rows, long largest, int maxBlock, CancellationToken token)
    {
        var file = new SqlSpillFile(resources, maxBlock);
        try
        {
            foreach (var row in rows)
            {
                token.ThrowIfCancellationRequested();
                file.WriteBlock(SqlSortEntryCodec.Encode(row), token);
            }

            file.Rewind();
            return new(file, readToken => ReadUnpacked(file, readToken), largest, maxBlock);
        }
        catch
        {
            file.Dispose();
            throw;
        }
    }

    /// <summary>Applies SQL ordering with encounter order as a final key.</summary>
    /// <param name="left">First sort entry.</param>
    /// <param name="right">Second sort entry.</param>
    /// <returns>Ordering of the entries.</returns>
    private int Compare(SqlSortEntry left, SqlSortEntry right)
    {
        var keys = CompareKeys(left, right);
        return keys == 0 ? left.Position.CompareTo(right.Position) : keys;
    }

    /// <summary>Compares SQL keys without the encounter-order tie breaker.</summary>
    /// <param name="left">First sort entry.</param>
    /// <param name="right">Second sort entry.</param>
    /// <returns>Ordering of the SQL keys.</returns>
    private int CompareKeys(SqlSortEntry left, SqlSortEntry right)
    {
        for (var index = 0; index < order.Length; index++)
        {
            var comparison = order[index].Compare(left.Keys[index], right.Keys[index]);
            if (comparison != 0)
            {
                return comparison;
            }
        }

        return 0;
    }

    /// <summary>Fails explicitly before using additional sort memory.</summary>
    /// <param name="bytes">Requested bytes.</param>
    /// <exception cref="InvalidOperationException">The request exceeds the query memory budget.</exception>
    private void Reserve(long bytes)
    {
        if (!resources.TryReserve(bytes))
        {
            throw new InvalidOperationException("Sort exceeded query_memory_bytes.");
        }
    }

    /// <summary>Releases retained rows and their buffer capacity.</summary>
    private void ReleaseRows()
    {
        _rows = [];
        resources.Release(_reserved);
        _reserved = 0;
        _largest = 0;
        _maxBlock = 0;
    }

    /// <summary>Ownership and frame bounds of one sorted run.</summary>
    /// <param name="File">Owned spill storage.</param>
    /// <param name="Read">Opens the run reader.</param>
    /// <param name="Largest">Largest row's estimated memory charge.</param>
    /// <param name="MaxBlock">Largest encoded row.</param>
    private sealed record Run(IDisposable File, Func<CancellationToken, IEnumerable<SqlSortEntry>> Read, long Largest, int MaxBlock) : IDisposable
    {
        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Dispose() => File.Dispose();
    }
}
