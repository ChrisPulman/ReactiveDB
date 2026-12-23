// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks map-valued implicit choices bind recursive common types before evaluation.</summary>
public sealed class StructuralMapCoalesceTests
{
    /// <summary>Promoted map declaration.</summary>
    private const string MapType = "MAP(BIGINT, DOUBLE)";

    /// <summary>Expected promoted first value.</summary>
    private const double FirstValue = 2;

    /// <summary>Expected promoted second value.</summary>
    private const double SecondValue = 3.5;

    /// <summary>Typed null branches promote keys and values even when no rows or values are available.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TypedNullsAndEmptyCtasRetainCommonMap()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE source (a MAP(INTEGER, INTEGER), b MAP(BIGINT, DOUBLE))", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("CREATE TABLE empty_result AS SELECT COALESCE(a,b) AS m FROM source", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO source VALUES (NULL,NULL)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("CREATE TABLE null_result AS SELECT COALESCE(a,b) AS m FROM source", CancellationToken.None);
        foreach (var table in new[] { "empty_result", "null_result" })
        {
            var column = await db.Current.QuerySql($"DESCRIBE {table}", CancellationToken.None).SingleAsync();
            await Assert.That(column["column_type"]).IsEqualTo(MapType);
        }

        var row = await db.Current.QuerySql("SELECT m FROM null_result", CancellationToken.None).SingleAsync();
        await Assert.That(row["m"]).IsNull();
    }

    /// <summary>Each selected branch converts map children to the common declaration.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SelectedMapChildrenArePromoted()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE source (id INTEGER, a MAP(INTEGER, INTEGER), b MAP(BIGINT, DOUBLE))", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO source VALUES (1,MAP([1],[2]),NULL),(2,NULL,MAP([CAST(1 AS BIGINT)],[3.5]))", CancellationToken.None);
        const string sql = "SELECT TYPEOF(COALESCE(a,b)) AS kind, MAP_EXTRACT_VALUE(COALESCE(a,b), CAST(1 AS BIGINT)) AS value FROM source ORDER BY id";
        var rows = await db.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows[0]["kind"]).IsEqualTo(MapType);
        await Assert.That(rows[1]["kind"]).IsEqualTo(MapType);
        await Assert.That(rows[0]["value"]).IsEqualTo(FirstValue);
        await Assert.That(rows[1]["value"]).IsEqualTo(SecondValue);
    }

    /// <summary>Incompatible child shapes fail binding even when both runtime branches are null.</summary>
    /// <param name="left">First typed map.</param>
    /// <param name="right">Incompatible typed map.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("MAP(INTEGER, INTEGER)", "MAP(STRUCT(x INTEGER), INTEGER)")]
    [Arguments("MAP(INTEGER, INTEGER)", "MAP(INTEGER, STRUCT(x INTEGER))")]
    public async Task IncompatibleChildrenAreRejected(string left, string right)
    {
        var sql = $"SELECT COALESCE(CAST(NULL AS {left}), CAST(NULL AS {right})) AS m";
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }
}
