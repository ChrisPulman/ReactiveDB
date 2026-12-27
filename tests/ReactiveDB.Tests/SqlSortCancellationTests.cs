// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks that library-owned sorts and scans observe cancellation and leave blocked callers (R10).</summary>
public sealed class SqlSortCancellationTests
{
    /// <summary>Rows below the asynchronous sort threshold.</summary>
    private const int SmallRows = 8;

    /// <summary>Rows at or above the asynchronous sort threshold.</summary>
    private const int LargeRows = AsyncWork.SortYieldThreshold + 44;

    /// <summary>Comparisons allowed before cancellation is requested.</summary>
    private const int ComparisonLimit = 3;

    /// <summary>Scan batches covered by table scan scenarios.</summary>
    private const int ScanBatches = 2;

    /// <summary>Rows scanned from a table, spanning two scan batches.</summary>
    private const int ScanRows = AsyncWork.ScanBatch * ScanBatches;

    /// <summary>Queries whose final ordering is a library-owned comparison sort.</summary>
    private static readonly string[] Queries =
    [
        "SELECT v FROM t ORDER BY v",
        "SELECT DISTINCT v FROM t ORDER BY v",
        "SELECT v, COUNT(*) AS n FROM t GROUP BY v ORDER BY v",
        "SELECT v, ROW_NUMBER() OVER () AS n FROM t ORDER BY v",
        "SELECT ROW_NUMBER() OVER (ORDER BY v) AS n FROM t",
    ];

    /// <summary>Whether the current thread is the dedicated blocked caller started by <see cref="OnDedicatedThread{T}"/>.</summary>
    [ThreadStatic]
    private static bool _onCallerThread;

    /// <summary>Gets column bindings for gated values.</summary>
    private static Dictionary<string, Func<Gate, object?>> Columns { get; } = new(StringComparer.OrdinalIgnoreCase) { ["v"] = static gate => gate };

    /// <summary>Cancellation raised from a comparison stops every later comparison and surfaces as cancellation.</summary>
    /// <param name="query">Index into <see cref="Queries"/>.</param>
    /// <param name="rows">Row count.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [MatrixDataSource]
    public async Task SortStopsComparingAfterCancellation([Matrix(0, 1, 2, 3, 4)] int query, [Matrix(SmallRows, LargeRows)] int rows)
    {
        using var cancellation = new CancellationTokenSource();
        var probe = new Probe(cancellation, ComparisonLimit);
        var source = Gates(rows, probe).ToAsyncEnumerable();
        await Assert.That(async () => await source.QuerySql(Queries[query], Columns, cancellation.Token).ToArrayAsync()).Throws<OperationCanceledException>();
        await Assert.That(probe.Comparisons).IsEqualTo(ComparisonLimit);
    }

    /// <summary>Uncancelled guarded sorts keep the ascending order.</summary>
    /// <param name="query">Index into the value-returning <see cref="Queries"/>.</param>
    /// <param name="rows">Row count.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [MatrixDataSource]
    public async Task SortOrderIsUnchanged([Matrix(0, 1, 2, 3)] int query, [Matrix(SmallRows, LargeRows)] int rows)
    {
        using var cancellation = new CancellationTokenSource();
        var probe = new Probe(cancellation, -1);
        var results = await Gates(rows, probe).ToAsyncEnumerable().QuerySql(Queries[query], Columns, CancellationToken.None).ToArrayAsync();
        await Assert.That(results.Length).IsEqualTo(rows);
        for (var index = 0; index < rows; index++)
        {
            await Assert.That(((Gate)results[index]["v"]!).Value).IsEqualTo(index);
        }
    }

    /// <summary>Sorting at the threshold moves comparisons off a dedicated caller thread; smaller sorts stay inline.</summary>
    /// <param name="rows">Row count.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(SmallRows)]
    [Arguments(LargeRows)]
    public async Task LargeSortsLeaveTheCaller(int rows)
    {
        using var cancellation = new CancellationTokenSource();
        var probe = new Probe(cancellation, -1);
        var source = Gates(rows, probe).ToAsyncEnumerable();
        var results = await OnDedicatedThread(() => source.QuerySql(Queries[0], Columns, CancellationToken.None).ToArrayAsync().AsTask(), probe);
        var large = rows >= AsyncWork.SortYieldThreshold;
        await Assert.That(results.Length).IsEqualTo(rows);
        await Assert.That(probe.Comparisons).IsGreaterThan(0);

        // The marker count is reported alongside the thread-identity count so a failure shows which one disagrees.
        await Assert.That((probe.Comparisons, probe.CallerComparisons, probe.MarkedComparisons, probe.PoolComparisons, probe.CallerStack))
            .IsEqualTo((probe.Comparisons, large ? 0 : probe.Comparisons, probe.MarkedComparisons, large ? probe.Comparisons : 0, large ? null : probe.CallerStack));
    }

    /// <summary>A table scan yields to the thread pool after each scan batch, so a rejecting filter cannot hold a dedicated caller thread.</summary>
    /// <returns>Assertion completion.</returns>
    /// <remarks>
    /// The first pool continuation waits for the dedicated caller to return its pending task.
    /// This prevents a fast worker from completing MoveNextAsync before the caller can await it.
    /// </remarks>
    [Test]
    public async Task TableScanLeavesTheCallerAtABatchBoundary()
    {
        const int Batches = 4;
        const int Rows = AsyncWork.ScanBatch * Batches;
        var table = new Table<int, int>(static row => row);
        _ = await table.InsertAsync(Enumerable.Range(0, Rows), CancellationToken.None);
        var onCaller = new List<bool>(Rows);
        Thread? caller = null;
        var columns = new Dictionary<string, Func<int, object?>>(StringComparer.OrdinalIgnoreCase) { ["v"] = Record };
        var rows = table.ReadAsync(CancellationToken.None);
        var boundary = new AsyncLocal<Lock?>(static change =>
        {
            if (change.ThreadContextChanged && change.CurrentValue is { } gate)
            {
                using var scope = gate.EnterScope();
            }
        });
        var results = await OnDedicatedThread(() =>
        {
            caller = Thread.CurrentThread;
            var gate = new Lock();
            using var scope = gate.EnterScope();
            boundary.Value = gate;
            return rows.QuerySql("SELECT v FROM t WHERE v < 0", columns, CancellationToken.None).ToArrayAsync().AsTask();
        });
        var handoff = onCaller.IndexOf(false);
        await Assert.That(results).IsEmpty();
        await Assert.That(onCaller.Count).IsEqualTo(Rows);
        await Assert.That(handoff).IsEqualTo(AsyncWork.ScanBatch - 1);
        await Assert.That(onCaller.LastIndexOf(true)).IsEqualTo(handoff - 1);

        object? Record(int row)
        {
            onCaller.Add(ReferenceEquals(Thread.CurrentThread, caller));
            return row;
        }
    }

    /// <summary>A table scan observes cancellation requested between scan batches.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task TableScanObservesCancellationAcrossBatches()
    {
        var table = new Table<int, int>(static row => row);
        _ = await table.InsertAsync(Enumerable.Range(0, ScanRows), CancellationToken.None);
        using var cancellation = new CancellationTokenSource();
        var reads = 0;
        var columns = new Dictionary<string, Func<int, object?>>(StringComparer.OrdinalIgnoreCase)
        {
            ["v"] = row =>
            {
                reads++;
                if (reads == AsyncWork.ScanBatch - 1)
                {
                    cancellation.Cancel();
                }

                return row;
            },
        };
        var query = table.ReadAsync(cancellation.Token).QuerySql("SELECT v FROM t WHERE v < 0", columns, cancellation.Token);
        await Assert.That(async () => await query.ToArrayAsync()).Throws<OperationCanceledException>();
        await Assert.That(reads).IsEqualTo(AsyncWork.ScanBatch - 1);
    }

    /// <summary>The array overload stops comparing after cancellation and rejects a pre-cancelled token.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ArraySortObservesCancellation()
    {
        using var cancellation = new CancellationTokenSource();
        var comparisons = 0;
        var items = Descending(LargeRows);
        await Assert.That(() => AsyncWork.Sort(items, Compare, cancellation.Token)).Throws<OperationCanceledException>();
        await Assert.That(comparisons).IsEqualTo(ComparisonLimit);
        await Assert.That(() => AsyncWork.Sort(items, Compare, cancellation.Token)).Throws<OperationCanceledException>();
        await Assert.That(comparisons).IsEqualTo(ComparisonLimit);
        var sorted = Descending(SmallRows);
        AsyncWork.Sort(sorted, static (left, right) => left.CompareTo(right), CancellationToken.None);
        for (var index = 0; index < SmallRows; index++)
        {
            await Assert.That(sorted[index]).IsEqualTo(index);
        }

        int Compare(int left, int right)
        {
            comparisons++;
            if (comparisons == ComparisonLimit)
            {
                cancellation.Cancel();
            }

            return left.CompareTo(right);
        }
    }

    /// <summary>Runs a delegate's synchronous prefix on a dedicated non-pool thread marked as the blocked caller.</summary>
    /// <typeparam name="T">Result type.</typeparam>
    /// <param name="start">Asynchronous operation.</param>
    /// <param name="probe">Optional probe told which thread is the caller.</param>
    /// <returns>Operation result.</returns>
    private static async Task<T> OnDedicatedThread<T>(Func<Task<T>> start, Probe? probe = null)
    {
        var started = new TaskCompletionSource<Task<T>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            _onCallerThread = true;
            try
            {
                started.SetResult(start());
            }
            catch (Exception exception)
            {
                started.SetException(exception);
            }
            finally
            {
                _onCallerThread = false;
            }
        }) { IsBackground = true };
        probe?.Caller = thread;
        thread.Start();
        return await await started.Task;
    }

    /// <summary>Creates descending integers.</summary>
    /// <param name="count">Item count.</param>
    /// <returns>Items from count minus one down to zero.</returns>
    private static int[] Descending(int count)
    {
        var items = new int[count];
        for (var index = 0; index < count; index++)
        {
            items[index] = count - 1 - index;
        }

        return items;
    }

    /// <summary>Creates descending gated values so every sort must compare.</summary>
    /// <param name="count">Row count.</param>
    /// <param name="probe">Shared comparison probe.</param>
    /// <returns>Rows.</returns>
    private static IEnumerable<Gate> Gates(int count, Probe probe)
    {
        for (var value = count - 1; value >= 0; value--)
        {
            yield return new(value, probe);
        }
    }

    /// <summary>Counts comparisons and requests cancellation at a limit.</summary>
    /// <param name="source">Cancellation source.</param>
    /// <param name="limit">Comparison that cancels, or a negative value to never cancel.</param>
    private sealed class Probe(CancellationTokenSource source, int limit)
    {
        /// <summary>Gets the comparisons performed.</summary>
        internal int Comparisons { get; private set; }

        /// <summary>Gets or sets the dedicated caller thread.</summary>
        internal Thread? Caller { get; set; }

        /// <summary>Gets the comparisons performed on the blocked caller thread.</summary>
        internal int CallerComparisons { get; private set; }

        /// <summary>Gets the comparisons performed while the thread-static caller marker was set.</summary>
        internal int MarkedComparisons { get; private set; }

        /// <summary>Gets the comparisons performed on thread-pool threads.</summary>
        internal int PoolComparisons { get; private set; }

        /// <summary>Gets the stack of the first comparison on the caller thread, reported when a large sort stays on the caller.</summary>
        internal string? CallerStack { get; private set; }

        /// <summary>Records one comparison.</summary>
        internal void Compared()
        {
            Comparisons++;
            var current = Thread.CurrentThread;
            CallerComparisons += ReferenceEquals(current, Caller) ? 1 : 0;
            CallerStack ??= ReferenceEquals(current, Caller) ? Environment.StackTrace : null;
            MarkedComparisons += _onCallerThread ? 1 : 0;
            PoolComparisons += current.IsThreadPoolThread ? 1 : 0;

            if (Comparisons == limit)
            {
                source.Cancel();
            }
        }
    }

    /// <summary>An opaque comparable value that reports each comparison.</summary>
    /// <param name="value">Ordering value.</param>
    /// <param name="probe">Comparison probe.</param>
    private sealed class Gate(int value, Probe probe) : IComparable
    {
        /// <summary>Gets the ordering value.</summary>
        internal int Value => value;

        /// <inheritdoc/>
        public int CompareTo(object? obj)
        {
            probe.Compared();
            return value.CompareTo(((Gate)obj!).Value);
        }
    }
}
