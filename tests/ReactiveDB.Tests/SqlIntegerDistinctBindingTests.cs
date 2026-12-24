// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks semantic boundaries for direct distinct scans and row fallbacks.</summary>
public sealed class SqlIntegerDistinctBindingTests
{
    /// <summary>Unsupported keys must leave the plan available for a valid binding.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InvalidKeyDoesNotPartiallyBind()
    {
        const string column = "label";
        var layout = new SqlLayout("label VARCHAR, amount DECIMAL(10,2)");
        var plan = new SqlVectorizedPlan(layout, VectorExecution.Scalar);
        var columns = new Dictionary<string, Func<SqlRecord, object?>>(layout.Selectors, StringComparer.OrdinalIgnoreCase)
        {
            ["folded"] = SqlCollatedReader<SqlRecord>.Attach(layout.Selectors[column], SqlCollation.Parse("NOCASE")),
        };
        await Assert.That(plan.BindOutputDistinct([], columns, [])).IsFalse();
        await Assert.That(plan.BindOutputDistinct([column, "42"], columns, [])).IsFalse();
        await Assert.That(plan.BindOutputDistinct([column, "folded"], columns, [])).IsFalse();
        await Assert.That(plan.BindOutputDistinct(["amount"], columns, [])).IsFalse();
        await Assert.That(plan.BindOutputDistinct([column], columns, [])).IsTrue();
    }

    /// <summary>A scalar-only predicate is applied before choosing the first payload.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UnsupportedFilterPreservesFirstMatchingRow()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE readings (a INTEGER, k INTEGER)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("INSERT INTO readings VALUES (0,1), (-2,1), (3,1), (1,2)", CancellationToken.None);
        const string sql = "SELECT DISTINCT ON (k) a FROM readings WHERE abs(a) + 1 > 2";
        var actual = await SqlVectorizedFixture.AssertEquivalentAsync(database, sql, SqlVectorizedFixture.None);
        await Assert.That(actual).IsEqualTo("a=Int32:-2;\n");
    }

    /// <summary>Window and grouping operations finish before distinctness is evaluated.</summary>
    /// <param name="sql">SQL statement with repeated source rows.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT DISTINCT COUNT(*) OVER () AS n FROM t")]
    [Arguments("SELECT DISTINCT a FROM t GROUP BY a")]
    [Arguments("SELECT DISTINCT 1 AS n FROM t HAVING COUNT(*) > 0")]
    [Arguments("SELECT DISTINCT a FROM t WHERE length(s) = 1")]
    [Arguments("SELECT DISTINCT ON (a + 1) a FROM t")]
    public async Task DistinctRespectsNonStreamingClauses(string sql)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE t (a INTEGER, s VARCHAR)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("INSERT INTO t VALUES (1,'a'), (1,'b')", CancellationToken.None);
        var rows = await database.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
    }
}
