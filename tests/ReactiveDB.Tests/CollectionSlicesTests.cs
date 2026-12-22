// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks retained declarations for list slicing and resizing.</summary>
public sealed class CollectionSlicesTests
{
    /// <summary>Schema metadata column.</summary>
    private const string TypeColumn = "column_type";

    /// <summary>Preserves typed empty and all-null results when creating tables.</summary>
    /// <param name="expression">Collection expression.</param>
    /// <param name="expected">Expected result declaration.</param>
    /// <param name="empty">Whether the source has no rows.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("list_slice(v,1,2)", "DECIMAL(8,2)[]", true)]
    [Arguments("array_slice(v,1,2)", "DECIMAL(8,2)[]", false)]
    [Arguments("list_resize(v,4)", "DECIMAL(8,2)[]", true)]
    [Arguments("list_resize(v,4,NULL)", "DECIMAL(8,2)[]", false)]
    [Arguments("list_resize(v,4,CAST(7 AS DECIMAL(8,2)))", "DECIMAL(8,2)[]", true)]
    public async Task TypedCtasRetainsListDeclaration(string expression, string expected, bool empty)
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE source (v DECIMAL(8,2)[2])", CancellationToken.None);
        if (!empty)
        {
            _ = await db.ExecuteSqlAsync("INSERT INTO source VALUES (NULL)", CancellationToken.None);
        }

        _ = await db.ExecuteSqlAsync($"CREATE TABLE result AS SELECT {expression} AS value FROM source", CancellationToken.None);
        var schema = await db.Current.QuerySql("DESCRIBE result", CancellationToken.None).SingleAsync();
        await Assert.That(schema[TypeColumn]).IsEqualTo(expected);
        var rows = await db.Current.QuerySql("SELECT value FROM result", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(empty ? 0 : 1);
        if (!empty)
        {
            await Assert.That(rows[0]["value"]).IsNull();
        }
    }

    /// <summary>Preserves sliced and resized element values after typed table creation.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task MaterializedValuesRemainUnchanged()
    {
        const int second = 2;
        const int fill = 7;
        var db = new Database();
        _ = await db.ExecuteBatchAsync("CREATE TABLE source (v INTEGER[2]); INSERT INTO source VALUES ([1,2])", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("CREATE TABLE result AS SELECT list_slice(v,2,2) AS sliced, list_resize(v,3,CAST(7 AS INTEGER)) AS resized FROM source", CancellationToken.None);
        var row = await db.Current.QuerySql("SELECT sliced[1] AS s, resized[3] AS r FROM result", CancellationToken.None).SingleAsync();
        await Assert.That(row["s"]).IsEqualTo(second);
        await Assert.That(row["r"]).IsEqualTo(fill);
    }
}
