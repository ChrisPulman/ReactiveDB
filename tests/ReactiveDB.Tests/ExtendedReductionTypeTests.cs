// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static ReactiveDB.Tests.SqlCatalogTestHelpers;

namespace ReactiveDB.Tests;

/// <summary>Checks persisted aggregate declarations for extended integer inputs.</summary>
public sealed class ExtendedReductionTypeTests
{
    /// <summary>Source value exceeding the unsigned 64-bit range.</summary>
    private const string LargeValue = "18446744073709551616";

    /// <summary>Exact sum of the source values.</summary>
    private const string Total = "18446744073709551620";

    /// <summary>Average result column name.</summary>
    private const string AverageColumn = "a";

    /// <summary>Column declarations of the materialized result.</summary>
    private const string Types = "SELECT data_type FROM information_schema.columns WHERE table_name = 'totals' ORDER BY ordinal_position";

    /// <summary>Materializes global sums and averages with their aggregate result declarations.</summary>
    /// <param name="sourceType">Extended integer input type.</param>
    /// <param name="sumType">Expected sum declaration.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("UHUGEINT", "BIGNUM")]
    [Arguments("BIGNUM", "BIGNUM")]
    [Arguments("HUGEINT", "HUGEINT")]
    public async Task GlobalCtasPreservesAggregateTypes(string sourceType, string sumType)
    {
        var database = await PopulatedAsync(sourceType);
        _ = await database.ExecuteSqlAsync("CREATE TABLE totals AS SELECT SUM(v) AS s, AVG(v) AS a FROM source", CancellationToken.None);
        await Assert.That(await ReadAsync(database.Current, Types)).IsEqualTo($"{sumType},DOUBLE");
        var row = await database.Current.QuerySql("SELECT CAST(s AS VARCHAR) AS text, a FROM totals", CancellationToken.None).SingleAsync();
        const double expectedAverage = 9_223_372_036_854_775_808D;
        await Assert.That(row["text"]).IsEqualTo(Total);
        await Assert.That(row[AverageColumn]).IsEqualTo(expectedAverage);
    }

    /// <summary>Materializes window sums and averages without narrowing their result declarations.</summary>
    /// <param name="sourceType">Extended integer input type.</param>
    /// <param name="sumType">Expected sum declaration.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("UHUGEINT", "BIGNUM")]
    [Arguments("BIGNUM", "BIGNUM")]
    [Arguments("HUGEINT", "HUGEINT")]
    public async Task WindowCtasPreservesAggregateTypes(string sourceType, string sumType)
    {
        var database = await PopulatedAsync(sourceType);
        _ = await database.ExecuteSqlAsync("CREATE TABLE totals AS SELECT SUM(v) OVER () AS s, AVG(v) OVER () AS a FROM source", CancellationToken.None);
        await Assert.That(await ReadAsync(database.Current, Types)).IsEqualTo($"{sumType},DOUBLE");
        var rows = await database.Current.QuerySql("SELECT CAST(s AS VARCHAR) AS text, a FROM totals", CancellationToken.None).ToArrayAsync();
        const int expectedRows = 2;
        const double expectedAverage = 9_223_372_036_854_775_808D;
        await Assert.That(rows.Length).IsEqualTo(expectedRows);
        foreach (var row in rows)
        {
            await Assert.That(row["text"]).IsEqualTo(Total);
            await Assert.That(row[AverageColumn]).IsEqualTo(expectedAverage);
        }
    }

    /// <summary>Empty input still provides declarations for both global and window CTAS results.</summary>
    /// <param name="sourceType">Extended integer input type.</param>
    /// <param name="sumType">Expected sum declaration.</param>
    /// <param name="window">Whether to create a window rather than a global aggregate.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("UHUGEINT", "BIGNUM", false)]
    [Arguments("BIGNUM", "BIGNUM", false)]
    [Arguments("HUGEINT", "HUGEINT", false)]
    [Arguments("UHUGEINT", "BIGNUM", true)]
    [Arguments("BIGNUM", "BIGNUM", true)]
    [Arguments("HUGEINT", "HUGEINT", true)]
    public async Task EmptyInputRetainsAggregateTypes(string sourceType, string sumType, bool window)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync($"CREATE TABLE source (v {sourceType})", CancellationToken.None);
        var frame = window ? " OVER ()" : string.Empty;
        _ = await database.ExecuteSqlAsync($"CREATE TABLE totals AS SELECT SUM(v){frame} AS s, AVG(v){frame} AS a FROM source", CancellationToken.None);
        await Assert.That(await ReadAsync(database.Current, Types)).IsEqualTo($"{sumType},DOUBLE");
        var rows = await database.Current.QuerySql("SELECT s, a FROM totals", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(window ? 0 : 1);
        if (window)
        {
            return;
        }

        await Assert.That(rows[0]["s"]).IsNull();
        await Assert.That(rows[0][AverageColumn]).IsNull();
    }

    /// <summary>Creates typed source rows containing a wide integer and a small integer.</summary>
    /// <param name="sourceType">Declared input type.</param>
    /// <returns>Database containing the source rows.</returns>
    private static async Task<Database> PopulatedAsync(string sourceType)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync($"CREATE TABLE source (v {sourceType})", CancellationToken.None);
        _ = await database.ExecuteSqlAsync($"INSERT INTO source VALUES ('{LargeValue}'), ('4')", CancellationToken.None);
        return database;
    }
}
