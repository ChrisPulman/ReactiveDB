// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks compound text selection feeding computed projections across batch boundaries.</summary>
public sealed class VectorTextComputedPagingTests
{
    /// <summary>Input rows spanning several batches.</summary>
    private const int RecordCount = 10_003;

    /// <summary>Plan proving text filtering and arithmetic projection lower together.</summary>
    private const string Plan = "scan, filter, computed projection";

    /// <summary>Compound predicate selecting one of each four generated rows.</summary>
    private const string Predicate = "STARTS_WITH(s, 'alpha') AND (ENDS_WITH(s, 'tail') OR CONTAINS(s, 'missing')) AND LENGTH(s) > 3";

    /// <summary>Checks paging after text filtering consumes several batches before projecting numeric values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CompoundTextSelectionPagesAcrossBatches()
    {
        var db = await CreateAsync();
        const string sql = $"SELECT id + 1 AS shifted, id // 2 AS half FROM t WHERE {Predicate} LIMIT 3 OFFSET 2050";
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, Plan);
        await Assert.That(result).IsEqualTo("shifted=Int32:8201;half=Int32:4100;\nshifted=Int32:8205;half=Int32:4102;\nshifted=Int32:8209;half=Int32:4104;\n");
    }

    /// <summary>Checks an empty late page and full selected projection agree on all execution paths.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FullSelectionAndExhaustedOffset()
    {
        var db = await CreateAsync();
        const string sql = $"SELECT id * 2 AS doubled FROM t WHERE {Predicate}";
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, Plan);
        await Assert.That(result.StartsWith('!')).IsFalse();
        var empty = await SqlVectorizedFixture.AssertEquivalentAsync(db, $"{sql} LIMIT 3 OFFSET 10004", Plan);
        await Assert.That(empty).IsEqualTo(string.Empty);
    }

    /// <summary>Cancellation after a selected result interrupts each available execution mode.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CancellationStopsCompoundSelection()
    {
        var db = await CreateAsync();
        foreach (var mode in new[] { VectorExecution.Scalar, VectorExecution.Vector })
        {
            SqlVectorization.Enabled = true;
            SqlVectorization.Mode = mode;
            try
            {
                using var cancellation = new CancellationTokenSource();
                const string sql = $"SELECT id + 1 AS shifted FROM t WHERE {Predicate}";
                await using var cursor = db.Current.QuerySql(sql, cancellation.Token).GetAsyncEnumerator();
                await Assert.That(await cursor.MoveNextAsync()).IsTrue();
                await cancellation.CancelAsync();
                await Assert.That(async () => await cursor.MoveNextAsync()).Throws<OperationCanceledException>();
            }
            finally
            {
                SqlVectorization.Enabled = true;
                SqlVectorization.Mode = VectorExecution.Vector;
            }
        }
    }

    /// <summary>Creates alternating matches, nonmatches and null text rows.</summary>
    /// <returns>Database.</returns>
    private static async Task<Database> CreateAsync()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (id INTEGER, s VARCHAR)", CancellationToken.None);
        var count = RecordCount.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var sql = $"INSERT INTO t SELECT i, CASE WHEN i % 4 = 0 THEN 'alpha-tail' WHEN i % 4 = 1 THEN NULL ELSE 'beta' END FROM range({count}) r(i)";
        _ = await db.ExecuteSqlAsync(sql, CancellationToken.None);
        return db;
    }
}
