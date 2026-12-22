// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks ranked window extrema list declarations through CTAS.</summary>
public sealed class RankedExtremaWindowSchemaTests
{
    /// <summary>Number of projected extrema columns.</summary>
    private const int ColumnCount = 2;

    /// <summary>Number of source rows.</summary>
    private const int RowCount = 3;

    /// <summary>Checks empty and populated CTAS preserve the input element declaration.</summary>
    /// <param name="type">Source element declaration.</param>
    /// <param name="empty">Whether the window input is empty.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("INTEGER", false)]
    [Arguments("INTEGER", true)]
    [Arguments("BIGINT", false)]
    [Arguments("BIGINT", true)]
    [Arguments("DECIMAL(10,2)", false)]
    [Arguments("DECIMAL(10,2)", true)]
    [Arguments("VARCHAR", false)]
    [Arguments("VARCHAR", true)]
    [Arguments("DOUBLE", false)]
    [Arguments("DOUBLE", true)]
    public async Task RankedWindowDeclarationsSurviveCtas(string type, bool empty)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync($"CREATE TABLE source(v {type})", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("INSERT INTO source VALUES (3),(1),(2)", CancellationToken.None);
        var filter = empty ? " WHERE FALSE" : string.Empty;
        const string projection = "SELECT min(v,2) OVER () AS smallest, max(v,2) OVER () AS largest FROM source";
        _ = await database.ExecuteSqlAsync($"CREATE TABLE ranked AS {projection}{filter}", CancellationToken.None);
        var schema = await database.Current.QuerySql("DESCRIBE ranked", CancellationToken.None).ToArrayAsync();
        await Assert.That(schema.Length).IsEqualTo(ColumnCount);
        foreach (var column in schema)
        {
            await Assert.That(column["column_type"]).IsEqualTo($"{type}[]");
        }

        var rows = await database.Current.QuerySql("SELECT len(smallest) AS low_count, len(largest) AS high_count FROM ranked", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(empty ? 0 : RowCount);
        foreach (var row in rows)
        {
            await Assert.That(row["low_count"]).IsEqualTo((long)ColumnCount);
            await Assert.That(row["high_count"]).IsEqualTo((long)ColumnCount);
        }
    }
}
