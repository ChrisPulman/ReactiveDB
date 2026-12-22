// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks application scalar composition with physical SQL tables.</summary>
public sealed class ApplicationScalarCompositionTests
{
    /// <summary>The registered extension version.</summary>
    private const string Version = "1.0.0";

    /// <summary>The expected first computed value.</summary>
    private const int Five = 5;

    /// <summary>The expected nested computed value.</summary>
    private const int Nine = 9;

    /// <summary>The first nested result.</summary>
    private const int Eleven = 11;

    /// <summary>The second nested result.</summary>
    private const int Nineteen = 19;

    /// <summary>The number of qualifying source rows.</summary>
    private const int TwoRows = 2;

    /// <summary>The expected aggregate result.</summary>
    private const decimal Total = 14M;

    /// <summary>Checks binary predicates, nested binary and ternary calls, and projection aliases.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PredicateAndNestedAliases()
    {
        var db = await CreateAsync();
        const string sql = "SELECT app_add(a,b) AS combined, app_add(app_add(a,b),app_three(a,b,1)) AS nested "
            + "FROM source WHERE app_add(a,b) >= 5 ORDER BY id";
        var rows = await db.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(TwoRows);
        await Assert.That(rows[0]["combined"]).IsEqualTo(Five);
        await Assert.That(rows[0]["nested"]).IsEqualTo(Eleven);
        await Assert.That(rows[1]["combined"]).IsEqualTo(Nine);
        await Assert.That(rows[1]["nested"]).IsEqualTo(Nineteen);
    }

    /// <summary>Persists composed results selected from a physical source and aggregates their alias.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InsertSelectAndAggregateComposition()
    {
        var db = await CreateAsync();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE destination (id INTEGER, value INTEGER)", token);
        _ = await db.ExecuteSqlAsync("INSERT INTO destination SELECT id, app_three(a,b,0) FROM source WHERE app_add(a,b) >= 5", token);
        var stored = await db.Current.QuerySql("SELECT value FROM destination ORDER BY id", token).ToArrayAsync();
        await Assert.That(stored.Length).IsEqualTo(TwoRows);
        await Assert.That(stored[0]["value"]).IsEqualTo(Five);
        await Assert.That(stored[1]["value"]).IsEqualTo(Nine);
        var aggregate = await db.Current.QuerySql("SELECT SUM(app_add(value,0)) AS total FROM destination", token).SingleAsync();
        await Assert.That(aggregate["total"]).IsEqualTo(Total);
        var alias = await db.Current.QuerySql("SELECT SUM(combined) AS total FROM (SELECT app_add(a,b) AS combined FROM source WHERE app_add(a,b) >= 5) projected", token).SingleAsync();
        await Assert.That(alias["total"]).IsEqualTo(Total);
    }

    /// <summary>Creates and activates binary and ternary functions with a physical input table.</summary>
    /// <returns>The populated database.</returns>
    private static async Task<Database> CreateAsync()
    {
        var db = new Database([new("composition", Version, [
            ApplicationScalarFunction.Create<int, int, int>("app_add", static (left, right) => left + right),
            ApplicationScalarFunction.Create<int, int, int, int>("app_three", static (first, second, third) => first + second + third),
        ])]);
        _ = await db.ExecuteSqlAsync("LOAD composition", CancellationToken.None);
        _ = await db.ExecuteBatchAsync("CREATE TABLE source (id INTEGER, a INTEGER, b INTEGER); INSERT INTO source VALUES (1,1,2),(2,2,3),(3,4,5),(4,NULL,9)", CancellationToken.None);
        return db;
    }
}
