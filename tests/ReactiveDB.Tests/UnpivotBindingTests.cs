// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises UNPIVOT composition and binding failures.</summary>
public sealed class UnpivotBindingTests
{
    /// <summary>Preserves identifiers and string literals that share the keyword spelling.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task KeywordAsIdentifier()
    {
        const string sql = "SELECT unpivot, 'UNPIVOT (' AS literal FROM (VALUES (1)) t(unpivot)";
        await GroupingAssertions.CheckAsync(sql, [[1, "UNPIVOT ("]]);
    }

    /// <summary>Aggregates a dynamic list inside a common table expression.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MonthTotals()
    {
        const string sql = "WITH sales AS (UNPIVOT (VALUES (7,120,135),(8,NULL,90)) t(store,jan,feb) ON COLUMNS(* EXCLUDE (store)) INTO NAME month VALUE amount) "
            + "SELECT month, SUM(amount) AS total FROM sales GROUP BY month ORDER BY month";
        const decimal jan = 120;
        const decimal feb = 225;
        await GroupingAssertions.CheckAsync(sql, [["feb", feb], ["jan", jan]]);
    }

    /// <summary>Verifies scalar transforms and default field names.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Expressions()
    {
        const string sql = "UNPIVOT (VALUES (2,'ok')) t(A,b) ON (a * 2)::VARCHAR, b;";
        await GroupingAssertions.CheckAsync(sql, [["A", "4"], ["b", "ok"]]);
    }

    /// <summary>Resolves retained and generated columns in outer clauses.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ProjectionAndFilter()
    {
        const string sql = "SELECT metric AS __unpivot_0 FROM (VALUES (1,2)) t(a,b) UNPIVOT (n FOR metric IN (COLUMNS(*))) WHERE n > 1";
        await GroupingAssertions.CheckAsync(sql, [["b"]]);
    }

    /// <summary>Supports standalone FROM with trailing clauses.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Ordered()
    {
        const string sql = "FROM (VALUES (1,2)) t(a,b) UNPIVOT (n FOR metric IN (a,b)) ORDER BY n LIMIT 1";
        await GroupingAssertions.CheckAsync(sql, [["a", 1]]);
    }

    /// <summary>Describes an empty result and copies rows into a catalog table.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Catalog()
    {
        var database = new Database();
        const string sql = "DESCRIBE UNPIVOT range(0) t(i) ON i";
        var schema = await database.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(schema[0]["column_name"]).IsEqualTo("name");
        await Assert.That(schema[1]["column_name"]).IsEqualTo("value");
        const string create = "CREATE TABLE tall AS UNPIVOT (VALUES (1,2)) t(a,b) ON a,b";
        _ = await database.ExecuteSqlAsync(create, CancellationToken.None);
        var row = await database.Current.QuerySql("SELECT name FROM tall ORDER BY value LIMIT 1", CancellationToken.None).SingleAsync();
        await Assert.That(row["name"]).IsEqualTo("a");
    }

    /// <summary>Stops before emitting further rows from the same source.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CancelBetweenColumns()
    {
        using var producer = new CancellationTokenSource();
        using var consumer = new CancellationTokenSource();
        var query = new Database().Current.QuerySql("UNPIVOT (VALUES (1,2)) t(a,b) ON a,b", producer.Token);
        await using var cursor = query.GetAsyncEnumerator(consumer.Token);
        await Assert.That(await cursor.MoveNextAsync()).IsTrue();
        await consumer.CancelAsync();
        await Assert.That(async () => await cursor.MoveNextAsync()).Throws<OperationCanceledException>();
    }

    /// <summary>Rejects invalid groups before reading any data.</summary>
    /// <param name="sql">Invalid statement.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("UNPIVOT t")]
    [Arguments("UNPIVOT t ON a INTO b")]
    [Arguments("UNPIVOT range(2) t(i) ON COLUMNS(* EXCLUDE i)")]
    [Arguments("UNPIVOT range(2) t(i) ON i INTO NAME n VALUE n")]
    [Arguments("UNPIVOT (VALUES (1,2)) t(a,b) ON a+b")]
    [Arguments("UNPIVOT range(2) t(i) ON 1")]
    [Arguments("SELECT 1 UNPIVOT (v FOR k IN (a))")]
    [Arguments("FROM t UNPIVOT (broken)")]
    [Arguments("FROM t UNPIVOT (v FOR k IN (a)")]
    public async Task Invalid(string sql) =>
        await Assert.That(() => new Database().Current.QuerySql(sql, CancellationToken.None)).Throws<FormatException>();

    /// <summary>Requires known excluded columns.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UnknownExclusion()
    {
        const string sql = "UNPIVOT range(2) t(i) ON COLUMNS(* EXCLUDE (bad))";
        await Assert.That(static () => new Database().Current.QuerySql(sql, CancellationToken.None)).Throws<ArgumentException>();
    }
}
