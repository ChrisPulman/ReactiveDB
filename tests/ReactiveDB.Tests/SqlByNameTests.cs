// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises name-aligned SQL unions over catalog tables.</summary>
public sealed class SqlByNameTests
{
    /// <summary>Second input value.</summary>
    private const int Two = 2;

    /// <summary>Third input value.</summary>
    private const int Three = 3;

    /// <summary>Number of rows produced from both populated tables.</summary>
    private const int Four = 4;

    /// <summary>Multiplier used to distinguish values in different columns.</summary>
    private const int Ten = 10;

    /// <summary>Projected value for the second row.</summary>
    private const int Twenty = 20;

    /// <summary>Aligns reordered columns, adds missing columns, and pads each side with nulls.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task UnionAllAlignsAndPadsColumns()
    {
        var snapshot = await PrepareAsync();
        const string sql = "SELECT x, id FROM a UNION ALL BY NAME SELECT id, y FROM b";
        var rows = await snapshot.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Four);
        await Assert.That(rows[0].Count).IsEqualTo(Three);
        await Assert.That(rows[0]["x"]).IsEqualTo(Ten);
        await Assert.That(rows[0]["id"]).IsEqualTo(1);
        await Assert.That(rows[0]["y"]).IsNull();
        await Assert.That(rows[Two]["x"]).IsNull();
        await Assert.That(rows[Two]["id"]).IsEqualTo(Two);
        await Assert.That(rows[Two]["y"]).IsEqualTo(Twenty);
    }

    /// <summary>Removes duplicate rows after name alignment while ALL preserves them.</summary>
    /// <param name="modifier">Optional ALL modifier.</param>
    /// <param name="expected">Expected number of rows.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("", Two)]
    [Arguments("ALL", Four)]
    public async Task DuplicateRowsAreComparedAfterAlignment(string modifier, int expected)
    {
        var snapshot = await PrepareAsync();
        var sql = $"SELECT id, x FROM a UNION {modifier} BY NAME SELECT x, id FROM a";
        var rows = await snapshot.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(expected);
        foreach (var row in rows)
        {
            await Assert.That((int)row["x"]!).IsEqualTo((int)row["id"]! * Ten);
        }
    }

    /// <summary>Includes columns from an empty input in the resulting schema.</summary>
    /// <param name="sql">Query with an empty left or right side.</param>
    /// <param name="missing">Column absent from the populated side.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("SELECT x FROM a WHERE id = 0 UNION ALL BY NAME SELECT id, y FROM b", "x")]
    [Arguments("SELECT id, x FROM a UNION ALL BY NAME SELECT y FROM b WHERE id = 0", "y")]
    public async Task EmptyInputStillContributesColumns(string sql, string missing)
    {
        var snapshot = await PrepareAsync();
        var rows = await snapshot.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Two);
        foreach (var row in rows)
        {
            await Assert.That(row.Count).IsEqualTo(Three);
            await Assert.That(row[missing]).IsNull();
        }
    }

    /// <summary>Expands wildcard columns independently for each input.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task WildcardsUseEachTableSchema()
    {
        var snapshot = await PrepareAsync();
        const string sql = "SELECT * FROM a UNION ALL BY NAME SELECT * FROM b";
        var rows = await snapshot.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Four);
        await Assert.That(rows[0].Count).IsEqualTo(Three);
        await Assert.That(rows[0]["y"]).IsNull();
        await Assert.That(rows[Two]["x"]).IsNull();
        await Assert.That(rows[Two]["id"]).IsEqualTo(Two);
        await Assert.That(rows[Two]["y"]).IsEqualTo(Twenty);
    }

    /// <summary>Aligns a wildcard with explicit fields by declaration order, preserving aliases.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task PositionalWildcard()
    {
        var snapshot = await PrepareAsync();
        const string query = "SELECT * FROM a UNION SELECT id AS key, y AS amount FROM b ORDER BY 1";
        var rows = await snapshot.QuerySql(query, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Three);
        await Assert.That(rows[1]["id"]).IsEqualTo(Two);
        await Assert.That(rows[1]["x"]).IsEqualTo(Twenty);
    }

    /// <summary>Creates two tables with overlapping and distinct column names.</summary>
    /// <returns>The committed database view.</returns>
    private static async Task<DatabaseSnapshot> PrepareAsync()
    {
        var database = new Database();
        var left = new TableDefinition<int, int>("a", static value => value).WithColumn("id", static value => value).WithColumn("x", static value => value * Ten);
        var right = new TableDefinition<int, int>("b", static value => value).WithColumn("id", static value => value).WithColumn("y", static value => value * Ten);
        _ = await database.WriteAsync(
            async (transaction, token) =>
            {
                _ = await transaction.Create(left).InsertAsync([1, Two], token);
                _ = await transaction.Create(right).InsertAsync([Two, Three], token);
            },
            CancellationToken.None);
        return database.Current;
    }
}
