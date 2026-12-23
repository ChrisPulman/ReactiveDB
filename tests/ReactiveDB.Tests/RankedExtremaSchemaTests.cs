// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks ranked extrema declarations when values cannot establish a schema.</summary>
public sealed class RankedExtremaSchemaTests
{
    /// <summary>Ranked and associated-value reductions over declared source columns.</summary>
    private const string Metrics = "min(n,2) AS lo, max(d,2) AS hi, arg_min(label,n) AS choice, "
        + "arg_min(label,n,2) AS choices, arg_max(day,n,2) AS days, arg_min(items,n,2) AS nested";

    /// <summary>Expected second ranked value.</summary>
    private const long Second = 2;

    /// <summary>Projected aggregate names in declaration order.</summary>
    private static readonly string[] MetricNames = ["lo", "hi", "choice", "choices", "days", "nested"];

    /// <summary>Projected aggregate types in declaration order.</summary>
    private static readonly string[] MetricTypes = ["BIGINT[]", "DECIMAL(10,2)[]", "VARCHAR", "VARCHAR[]", "DATE[]", "BIGINT[][]"];

    /// <summary>Ranked and associated outputs keep element declarations for empty and all-null groups.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EmptyAndNullGroupsRetainDeclarations()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE source (g INTEGER, n BIGINT, d DECIMAL(10,2), label VARCHAR, day DATE, items BIGINT[])", token);
        _ = await db.ExecuteSqlAsync($"CREATE TABLE empty_global AS SELECT {Metrics} FROM source", token);
        _ = await db.ExecuteSqlAsync($"CREATE TABLE empty_grouped AS SELECT g, {Metrics} FROM source WHERE FALSE GROUP BY g", token);
        await AssertSchemaAsync(db.Current, "empty_global", grouped: false);
        await AssertSchemaAsync(db.Current, "empty_grouped", grouped: true);
        var empty = await db.Current.QuerySql("SELECT * FROM empty_global", token).SingleAsync();
        await AssertNullMetricsAsync(empty);
        await Assert.That(await db.Current.QuerySql("SELECT * FROM empty_grouped", token).ToArrayAsync()).IsEmpty();

        _ = await db.ExecuteSqlAsync("INSERT INTO source VALUES (1,NULL,NULL,NULL,NULL,NULL), (2,NULL,NULL,NULL,NULL,NULL)", token);
        _ = await db.ExecuteSqlAsync($"CREATE TABLE null_groups AS SELECT g, {Metrics} FROM source GROUP BY g", token);
        await AssertSchemaAsync(db.Current, "null_groups", grouped: true);
        var groups = await db.Current.QuerySql("SELECT * FROM null_groups ORDER BY g", token).ToArrayAsync();
        await Assert.That(groups.Length).IsEqualTo((int)Second);
        foreach (var row in groups)
        {
            await AssertNullMetricsAsync(row);
        }
    }

    /// <summary>Materialized types retain sorted values and nested associated lists.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MaterializedRankedValuesFollowTheirDeclarations()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE source (g INTEGER, n BIGINT, d DECIMAL(10,2), label VARCHAR, day DATE, items BIGINT[])", token);
        _ = await db.ExecuteSqlAsync(
            "INSERT INTO source VALUES (3,2,2.00,'b','2026-01-02',[2]), (3,1,3.00,'a','2026-01-01',[1]), "
            + "(3,3,1.00,'c','2026-01-03',[3])",
            token);
        _ = await db.ExecuteSqlAsync($"CREATE TABLE ranked AS SELECT g, {Metrics} FROM source GROUP BY g", token);
        await AssertSchemaAsync(db.Current, "ranked", grouped: true);
        var row = await db.Current.QuerySql(
            "SELECT lo[1] AS low1, lo[2] AS low2, hi[1] AS high1, hi[2] AS high2, choice, choices[1] AS first_choice, "
            + "choices[2] AS second_choice, days[1] AS first_day, nested[1][1] AS first_nested, nested[2][1] AS second_nested FROM ranked",
            token).SingleAsync();
        const decimal largest = 3M;
        const decimal next = 2M;
        const int year = 2026;
        const int thirdDay = 3;
        await Assert.That(row["low1"]).IsEqualTo(1L);
        await Assert.That(row["low2"]).IsEqualTo(Second);
        await Assert.That(row["high1"]).IsEqualTo(largest);
        await Assert.That(row["high2"]).IsEqualTo(next);
        await Assert.That(row["choice"]).IsEqualTo("a");
        await Assert.That(row["first_choice"]).IsEqualTo("a");
        await Assert.That(row["second_choice"]).IsEqualTo("b");
        await Assert.That(row["first_day"]).IsEqualTo(new DateOnly(year, 1, thirdDay));
        await Assert.That(row["first_nested"]).IsEqualTo(1L);
        await Assert.That(row["second_nested"]).IsEqualTo(Second);
    }

    /// <summary>Verifies the stored type of every projected result.</summary>
    /// <param name="snapshot">Database snapshot.</param>
    /// <param name="table">Materialized result table.</param>
    /// <param name="grouped">Whether the group key is projected.</param>
    /// <returns>Test completion.</returns>
    private static async Task AssertSchemaAsync(DatabaseSnapshot snapshot, string table, bool grouped)
    {
        var names = grouped ? ["g", .. MetricNames] : MetricNames;
        var types = grouped ? ["INTEGER", .. MetricTypes] : MetricTypes;
        var fields = await snapshot.QuerySql($"SELECT name, type FROM pragma_table_info('{table}') ORDER BY cid", CancellationToken.None).ToArrayAsync();
        await Assert.That(fields.Length).IsEqualTo(names.Length);
        for (var index = 0; index < fields.Length; index++)
        {
            await Assert.That(fields[index]["name"]).IsEqualTo(names[index]);
            await Assert.That(fields[index]["type"]).IsEqualTo(types[index]);
        }
    }

    /// <summary>Checks that each reduction returns null for no eligible input.</summary>
    /// <param name="row">Aggregate output row.</param>
    /// <returns>Test completion.</returns>
    private static async Task AssertNullMetricsAsync(IReadOnlyDictionary<string, object?> row)
    {
        foreach (var name in MetricNames)
        {
            await Assert.That(row[name]).IsNull();
        }
    }
}
