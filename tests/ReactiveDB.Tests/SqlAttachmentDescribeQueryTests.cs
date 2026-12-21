// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks query descriptions bind attached relations without requiring source rows.</summary>
public sealed class SqlAttachmentDescribeQueryTests
{
    /// <summary>Shared column_name token.</summary>
    private const string NameField = "column_name";

    /// <summary>Shared column_type token.</summary>
    private const string TypeField = "column_type";

    /// <summary>Checks description verbs preserve projected aliases and attached column declarations.</summary>
    /// <param name="verb">Description command.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SHOW")]
    [Arguments("DESC")]
    [Arguments("DESCRIBE")]
    public async Task ProjectionAliases(string verb)
    {
        await using var connection = new DatabaseConnection(new Database());
        _ = await connection.ExecuteSqlAsync("ATTACH ':memory:' AS archive", CancellationToken.None);
        _ = await connection.ExecuteSqlAsync("CREATE TABLE archive.items (id BIGINT, label VARCHAR)", CancellationToken.None);
        var rows = await connection.QuerySql($"{verb} SELECT id AS item_id, label AS item_label FROM archive.items WHERE FALSE", CancellationToken.None).ToArrayAsync();
        const int columns = 2;
        await Assert.That(rows.Length).IsEqualTo(columns);
        await Assert.That(rows[0][NameField]).IsEqualTo("item_id");
        await Assert.That(rows[0][TypeField]).IsEqualTo("BIGINT");
        await Assert.That(rows[1][NameField]).IsEqualTo("item_label");
        await Assert.That(rows[1][TypeField]).IsEqualTo("VARCHAR");
    }

    /// <summary>Checks wildcard and CTE descriptions retain an empty attached relation's bound schema.</summary>
    /// <param name="query">Query to describe.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT * FROM archive.items")]
    [Arguments("SELECT t.* FROM archive.items AS t WHERE FALSE")]
    [Arguments("WITH source_rows AS (SELECT * FROM archive.items) SELECT * FROM source_rows")]
    public async Task StarsAndCte(string query)
    {
        await using var connection = new DatabaseConnection(new Database());
        _ = await connection.ExecuteSqlAsync("ATTACH ':memory:' AS archive", CancellationToken.None);
        _ = await connection.ExecuteSqlAsync("CREATE TABLE archive.items (id BIGINT, label VARCHAR)", CancellationToken.None);
        var rows = await connection.QuerySql($"DESCRIBE {query}", CancellationToken.None).ToArrayAsync();
        const int columns = 2;
        await Assert.That(rows.Length).IsEqualTo(columns);
        await Assert.That(rows[0][NameField]).IsEqualTo("id");
        await Assert.That(rows[0][TypeField]).IsEqualTo("BIGINT");
        await Assert.That(rows[1][NameField]).IsEqualTo("label");
        await Assert.That(rows[1][TypeField]).IsEqualTo("VARCHAR");
    }
}
