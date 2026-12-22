// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks lowered nullable Boolean global reductions against the row engine.</summary>
public sealed class BooleanReductionTests
{
    /// <summary>Rows spanning multiple batches and a partial tail.</summary>
    private const int RecordCount = 4099;

    /// <summary>Global Boolean reduction projection.</summary>
    private const string Projection = "SELECT COUNT(*) AS rows, COUNT(flag) AS present, MIN(flag) AS lo, MAX(flag) AS hi FROM t";

    /// <summary>Checks empty, null-only and multibatch input with sparse and empty filters.</summary>
    /// <param name="count">Generated rows.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(RecordCount)]
    public async Task NullableBooleanGlobalReductions(int count)
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (id INTEGER, flag BOOLEAN)", CancellationToken.None);
        var size = count.ToString(System.Globalization.CultureInfo.InvariantCulture);
        _ = await db.ExecuteSqlAsync($"INSERT INTO t SELECT i, CASE WHEN i % 3 = 0 THEN NULL ELSE i % 2 = 0 END FROM range({size}) r(i)", CancellationToken.None);
        var all = await SqlVectorizedFixture.AssertEquivalentAsync(db, Projection, SqlVectorizedFixture.Aggregate);
        await Assert.That(all.StartsWith('!')).IsFalse();
        const string totals = "SELECT SUM(flag) AS active_count, AVG(flag) AS active_fraction, BOOL_AND(flag) AS every_flag, BOOL_OR(flag) AS any_flag FROM t";
        var summary = await SqlVectorizedFixture.AssertEquivalentAsync(db, totals, SqlVectorizedFixture.Aggregate);
        await Assert.That(summary.StartsWith('!')).IsFalse();
        var sparse = await SqlVectorizedFixture.AssertEquivalentAsync(db, $"{Projection} WHERE id >= 4096", SqlVectorizedFixture.FilteredAggregate);
        await Assert.That(sparse.StartsWith('!')).IsFalse();
        var nulls = await SqlVectorizedFixture.AssertEquivalentAsync(db, $"{Projection} WHERE flag IS NULL", SqlVectorizedFixture.FilteredAggregate);
        await Assert.That(nulls.Contains("present=Int64:0;lo=:;hi=:;", StringComparison.Ordinal)).IsTrue();
        var empty = await SqlVectorizedFixture.AssertEquivalentAsync(db, $"{Projection} WHERE id < 0", SqlVectorizedFixture.FilteredAggregate);
        await Assert.That(empty).IsEqualTo("rows=Int64:0;present=Int64:0;lo=:;hi=:;\n");
    }

    /// <summary>Checks direct Boolean aliases and keeps non-Boolean inputs on the predicate path.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task BooleanAggregateDomains()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (b bool, i INTEGER)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO t VALUES (TRUE, 1), (NULL, 0), (FALSE, 2)", CancellationToken.None);
        const string query = "SELECT BOOL_AND(b) AS a, BOOL_OR(b) AS o FROM t";
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, query, SqlVectorizedFixture.Aggregate);
        await Assert.That(result).IsEqualTo("a=Boolean:False;o=Boolean:True;\n");
        var empty = await SqlVectorizedFixture.AssertEquivalentAsync(db, "SELECT BOOL_OR(i) AS o FROM t WHERE i < 0", SqlVectorizedFixture.None);
        await Assert.That(empty).IsEqualTo("o=:;\n");
    }

    /// <summary>Checks explicit truth ordering and null exclusion independently of equivalence.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FalsePrecedesTrueAndNullDoesNotContribute()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (flag BOOLEAN)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO t VALUES (TRUE), (NULL), (FALSE), (TRUE)", CancellationToken.None);
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, Projection, SqlVectorizedFixture.Aggregate);
        await Assert.That(result).IsEqualTo("rows=Int64:4;present=Int64:3;lo=Boolean:False;hi=Boolean:True;\n");
    }
}
