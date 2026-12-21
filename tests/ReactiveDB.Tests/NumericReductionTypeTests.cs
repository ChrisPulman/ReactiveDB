// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks numeric aggregate declarations and values in created tables.</summary>
public sealed class NumericReductionTypeTests
{
    /// <summary>Projection shared by global and grouped reductions.</summary>
    private const string Reductions = "SUM(n) AS total, AVG(n) AS mean, SUM(DISTINCT n) AS distinct_total, AVG(DISTINCT n) AS distinct_mean, "
        + "COUNT(n) AS counted, COUNT(DISTINCT n) AS distinct_count, SUM(n) FILTER (WHERE n > 2) AS filtered_total, "
        + "AVG(n) FILTER (WHERE n > 2) AS filtered_mean, COUNT(n) FILTER (WHERE n > 2) AS filtered_count";

    /// <summary>Aggregate declarations in projection order.</summary>
    private const string Types = "HUGEINT, DOUBLE, HUGEINT, DOUBLE, BIGINT, BIGINT, HUGEINT, DOUBLE, BIGINT";

    /// <summary>Grouped projection declarations including the key.</summary>
    private const string GroupedTypes = $"INTEGER, {Types}";

    /// <summary>Source table used for each independent case.</summary>
    private const string Source = "CREATE TABLE src (g INTEGER, n INTEGER)";

    /// <summary>Expected number of distinct non-null inputs.</summary>
    private const long DistinctCount = 2;

    /// <summary>Expected number of non-null inputs.</summary>
    private const long Count = 3;

    /// <summary>Expected fractional distinct average.</summary>
    private const double DistinctMean = 3.5;

    /// <summary>Expected integral total.</summary>
    private static readonly Int128 Total = 9;

    /// <summary>Expected distinct integral total.</summary>
    private static readonly Int128 DistinctTotal = 7;

    /// <summary>Expected filtered integral total.</summary>
    private static readonly Int128 FilteredTotal = 5;

    /// <summary>Empty global reductions retain declarations and null results; empty groups have no rows.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task EmptyInput()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync(Source, CancellationToken.None);
        _ = await db.ExecuteSqlAsync($"CREATE TABLE global_empty AS SELECT {Reductions} FROM src", CancellationToken.None);
        _ = await db.ExecuteSqlAsync($"CREATE TABLE grouped_empty AS SELECT g, {Reductions} FROM src GROUP BY g", CancellationToken.None);
        await Assert.That(await TypesAsync(db.Current, "global_empty")).IsEqualTo(Types);
        await Assert.That(await TypesAsync(db.Current, "grouped_empty")).IsEqualTo(GroupedTypes);
        await CheckNullAsync(await db.Current.QuerySql("SELECT * FROM global_empty", CancellationToken.None).SingleAsync());
        var groups = await db.Current.QuerySql("SELECT * FROM grouped_empty", CancellationToken.None).ToArrayAsync();
        await Assert.That(groups).IsEmpty();
    }

    /// <summary>All-null global and grouped inputs preserve types and null-versus-zero results.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task AllNullInput()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync(Source, CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO src VALUES (1, NULL), (1, NULL)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync($"CREATE TABLE global_null AS SELECT {Reductions} FROM src", CancellationToken.None);
        _ = await db.ExecuteSqlAsync($"CREATE TABLE grouped_null AS SELECT g, {Reductions} FROM src GROUP BY g", CancellationToken.None);
        await Assert.That(await TypesAsync(db.Current, "global_null")).IsEqualTo(Types);
        await Assert.That(await TypesAsync(db.Current, "grouped_null")).IsEqualTo(GroupedTypes);
        await CheckNullAsync(await db.Current.QuerySql("SELECT * FROM global_null", CancellationToken.None).SingleAsync());
        await CheckNullAsync(await db.Current.QuerySql("SELECT * FROM grouped_null", CancellationToken.None).SingleAsync());
    }

    /// <summary>Populated reductions preserve distinct and filtered values and an all-null group.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task PopulatedInput()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync(Source, CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO src VALUES (1, 2), (1, 2), (1, 5), (2, NULL)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync($"CREATE TABLE global_values AS SELECT {Reductions} FROM src", CancellationToken.None);
        _ = await db.ExecuteSqlAsync($"CREATE TABLE grouped_values AS SELECT g, {Reductions} FROM src GROUP BY g", CancellationToken.None);
        await Assert.That(await TypesAsync(db.Current, "global_values")).IsEqualTo(Types);
        await Assert.That(await TypesAsync(db.Current, "grouped_values")).IsEqualTo(GroupedTypes);
        await CheckValuesAsync(await db.Current.QuerySql("SELECT * FROM global_values", CancellationToken.None).SingleAsync());
        await CheckValuesAsync(await db.Current.QuerySql("SELECT * FROM grouped_values WHERE g = 1", CancellationToken.None).SingleAsync());
        await CheckNullAsync(await db.Current.QuerySql("SELECT * FROM grouped_values WHERE g = 2", CancellationToken.None).SingleAsync());
    }

    /// <summary>Reads declarations in ordinal order.</summary>
    /// <param name="snapshot">Snapshot to inspect.</param>
    /// <param name="table">Created table.</param>
    /// <returns>Comma-separated declarations.</returns>
    private static async Task<string> TypesAsync(DatabaseSnapshot snapshot, string table)
    {
        var row = await snapshot.QuerySql($"SELECT string_agg(type, ', ' ORDER BY cid) AS types FROM pragma_table_info('{table}')", CancellationToken.None).SingleAsync();
        return (string)row["types"]!;
    }

    /// <summary>Checks null reductions and non-null zero counts.</summary>
    /// <param name="row">Created aggregate row.</param>
    /// <returns>Completion.</returns>
    private static async Task CheckNullAsync(IReadOnlyDictionary<string, object?> row)
    {
        await Assert.That(row["total"]).IsNull();
        await Assert.That(row["mean"]).IsNull();
        await Assert.That(row["distinct_total"]).IsNull();
        await Assert.That(row["distinct_mean"]).IsNull();
        await Assert.That(row["filtered_total"]).IsNull();
        await Assert.That(row["filtered_mean"]).IsNull();
        await Assert.That(row["counted"]).IsEqualTo(0L);
        await Assert.That(row["distinct_count"]).IsEqualTo(0L);
        await Assert.That(row["filtered_count"]).IsEqualTo(0L);
    }

    /// <summary>Checks populated values after CTAS conversion to the declared types.</summary>
    /// <param name="row">Created aggregate row.</param>
    /// <returns>Completion.</returns>
    private static async Task CheckValuesAsync(IReadOnlyDictionary<string, object?> row)
    {
        await Assert.That(row["total"]).IsEqualTo(Total);
        await Assert.That(row["mean"]).IsEqualTo((double)Count);
        await Assert.That(row["distinct_total"]).IsEqualTo(DistinctTotal);
        await Assert.That(row["distinct_mean"]).IsEqualTo(DistinctMean);
        await Assert.That(row["counted"]).IsEqualTo(Count);
        await Assert.That(row["distinct_count"]).IsEqualTo(DistinctCount);
        await Assert.That(row["filtered_total"]).IsEqualTo(FilteredTotal);
        await Assert.That(row["filtered_mean"]).IsEqualTo((double)FilteredTotal);
        await Assert.That(row["filtered_count"]).IsEqualTo(1L);
    }
}
