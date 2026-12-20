// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks cancellation and allocation of lowered table aggregates against the row engine.</summary>
public sealed class SqlVectorizedExecutionTests
{
    /// <summary>Table declaration.</summary>
    private const string Declaration = "a INTEGER, b BIGINT, k INTEGER, d DOUBLE";

    /// <summary>Record that cancels the statement, inside the second batch.</summary>
    private const int CancelAt = 3000;

    /// <summary>Records offered to a canceled statement.</summary>
    private const int Offered = 10_000;

    /// <summary>Small allocation input.</summary>
    private const int Small = 4096;

    /// <summary>Large allocation input.</summary>
    private const int Large = 65_536;

    /// <summary>Allowed growth from the small to the large input: under one byte per extra row, so per-row or per-batch allocation fails but a pooled-buffer miss does not.</summary>
    private const long GrowthBudget = Large - Small;

    /// <summary>Measured executions per input.</summary>
    private const int Runs = 4;

    /// <summary>Distinct grouping keys.</summary>
    private const int Keys = 8;

    /// <summary>Distinct INTEGER values.</summary>
    private const int Values = 100;

    /// <summary>BIGINT multiplier.</summary>
    private const long Scale = 3;

    /// <summary>Queries covering the global, filtered and grouped paths.</summary>
    private static readonly string[] Queries =
    [
        "SELECT COUNT(*) AS c, SUM(b) AS s FROM t",
        "SELECT MIN(a) AS lo FROM t WHERE a > 5 OR b < 100",
        "SELECT k, SUM(a) AS s FROM t WHERE k <> 3 GROUP BY k",
    ];

    /// <summary>Distinct values and groups have bounded cardinality in this input.</summary>
    private static readonly string[] BatchQueries =
    [
        .. Queries,
        "SELECT k, COUNT(DISTINCT a) AS c, SUM(d) AS s, MAX(d) AS hi FROM t WHERE d IS NOT NULL GROUP BY k",
    ];

    /// <summary>A token canceled mid-batch stops the lowered scan at that record, as on the row engine.</summary>
    /// <param name="lowered">Whether to lower the query.</param>
    /// <param name="vector">Whether lowered queries use the vector kernels.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(true, false)]
    [Arguments(true, true)]
    public async Task CancellationStopsMidBatch(bool lowered, bool vector)
    {
        var layout = new SqlLayout(Declaration);
        var records = Records(layout, Offered);
        foreach (var sql in BatchQueries)
        {
            using var source = new CancellationTokenSource();
            var pulled = new int[1];
            var rows = Bind(layout, Pull(records, pulled, source), sql, lowered, vector, source.Token);
            await Assert.That(async () => await rows.ToArrayAsync()).Throws<OperationCanceledException>();
            await Assert.That((sql, pulled[0])).IsEqualTo((sql, CancelAt));
        }
    }

    /// <summary>A canceled token stops the lowered statement before it reads any record.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CanceledBeforeScan()
    {
        var layout = new SqlLayout(Declaration);
        using var source = new CancellationTokenSource();
        await source.CancelAsync();
        foreach (var sql in BatchQueries)
        {
            var pulled = new int[1];
            var rows = Bind(layout, Pull(Records(layout, Offered), pulled, source), sql, true, true, source.Token);
            await Assert.That(async () => await rows.ToArrayAsync()).Throws<OperationCanceledException>();
            await Assert.That(pulled[0]).IsEqualTo(0);
        }
    }

    /// <summary>Both the row engine and the lowered statement allocate per execution, not per record or batch.</summary>
    /// <param name="lowered">Whether to lower the query.</param>
    /// <param name="vector">Whether lowered queries use the vector kernels.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(true, false)]
    [Arguments(true, true)]
    public async Task AllocationIsIndependentOfRowCount(bool lowered, bool vector)
    {
        var layout = new SqlLayout(Declaration);
        var small = Records(layout, Small);
        var large = Records(layout, Large);
        foreach (var sql in lowered ? BatchQueries : Queries)
        {
            var smallBytes = await MinimumAsync(layout, small, sql, lowered, vector);
            var largeBytes = await MinimumAsync(layout, large, sql, lowered, vector);
            await Assert.That(smallBytes).IsGreaterThan(0L);
            await Assert.That((sql, smallBytes, largeBytes, largeBytes - smallBytes < GrowthBudget)).IsEqualTo((sql, smallBytes, largeBytes, true));
        }
    }

    /// <summary>Measures repeated executions and keeps the smallest, which excludes one-time JIT work.</summary>
    /// <param name="layout">Table layout.</param>
    /// <param name="records">Table records.</param>
    /// <param name="sql">Statement.</param>
    /// <param name="lowered">Whether to lower the query.</param>
    /// <param name="vector">Whether to use the vector kernels.</param>
    /// <returns>Smallest allocated bytes.</returns>
    private static async Task<long> MinimumAsync(SqlLayout layout, SqlRecord[] records, string sql, bool lowered, bool vector)
    {
        var minimum = long.MaxValue;
        for (var run = 0; run < Runs; run++)
        {
            minimum = Math.Min(minimum, await MeasureAsync(layout, records, sql, lowered, vector));
        }

        return minimum;
    }

    /// <summary>Measures the bytes one execution over a synchronous source allocates on this thread.</summary>
    /// <param name="layout">Table layout.</param>
    /// <param name="records">Table records.</param>
    /// <param name="sql">Statement.</param>
    /// <param name="lowered">Whether to lower the query.</param>
    /// <param name="vector">Whether to use the vector kernels.</param>
    /// <returns>Allocated bytes.</returns>
    private static async Task<long> MeasureAsync(SqlLayout layout, SqlRecord[] records, string sql, bool lowered, bool vector)
    {
        var before = GC.GetAllocatedBytesForCurrentThread();
        var count = 0;
        await foreach (var row in Bind(layout, records.ToAsyncEnumerable(), sql, lowered, vector, CancellationToken.None))
        {
            count += row.Count;
        }

        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        return count == 0 ? -1 : allocated;
    }

    /// <summary>Binds a statement over a table's records the way a table scan does.</summary>
    /// <param name="layout">Table layout.</param>
    /// <param name="source">Records.</param>
    /// <param name="sql">Statement.</param>
    /// <param name="lowered">Whether to lower the query.</param>
    /// <param name="vector">Whether lowered queries use the vector kernels.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>Result rows.</returns>
    private static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Bind(
        SqlLayout layout,
        IAsyncEnumerable<SqlRecord> source,
        string sql,
        bool lowered,
        bool vector,
        CancellationToken token)
    {
        SqlVectorization.Enabled = lowered;
        SqlVectorization.Mode = VectorFixture.Mode(vector);
        try
        {
            return SqlExtensions.Bind(source, SqlGrammar.Parse(sql), layout.Selectors, token, scan: (layout, false)).Rows;
        }
        finally
        {
            SqlVectorization.Enabled = true;
            SqlVectorization.Mode = VectorExecution.Vector;
        }
    }

    /// <summary>Builds records with nulls and a few keys.</summary>
    /// <param name="layout">Table layout.</param>
    /// <param name="count">Record count.</param>
    /// <returns>Records.</returns>
    private static SqlRecord[] Records(SqlLayout layout, int count)
    {
        var records = new SqlRecord[count];
        for (var index = 0; index < count; index++)
        {
            object? a = index % Keys == 0 ? null : index % Values;
            records[index] = layout.Build([a, index * Scale, index % Keys, (double)index], index);
        }

        return records;
    }

    /// <summary>Yields records, counting them and canceling the statement at <see cref="CancelAt"/>; disposal completes asynchronously.</summary>
    /// <param name="records">Records.</param>
    /// <param name="pulled">Receives the number of records read.</param>
    /// <param name="source">Statement cancellation.</param>
    /// <returns>Record stream.</returns>
    private static async IAsyncEnumerable<SqlRecord> Pull(SqlRecord[] records, int[] pulled, CancellationTokenSource source)
    {
        try
        {
            foreach (var record in records)
            {
                pulled[0]++;
                if (pulled[0] == CancelAt)
                {
                    await source.CancelAsync();
                }

                yield return record;
            }
        }
        finally
        {
            await Task.Yield();
        }
    }
}
