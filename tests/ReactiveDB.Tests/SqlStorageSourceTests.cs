// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks storage metadata relations in SQL queries.</summary>
public sealed class SqlStorageSourceTests
{
    /// <summary>Create Table.</summary>
    private const string CreateTable = "CREATE TABLE t (id INT PRIMARY KEY, label TEXT)";

    /// <summary>Name Field.</summary>
    private const string NameField = "column_name";

    /// <summary>Id Field.</summary>
    private const string IdField = "column_id";

    /// <summary>Label Column.</summary>
    private const string LabelColumn = "label";

    /// <summary>Field Count.</summary>
    private const int FieldCount = 2;

    /// <summary>Projects names and numeric column identifiers from a metadata source.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SelectSource()
    {
        var db = new Database();
        var token = CancellationToken.None;
        await db.ExecuteSqlAsync(CreateTable, token);
        await db.ExecuteSqlAsync("INSERT INTO t VALUES (1, 'label')", token);

        var rows = await db.Current.QuerySql(
            "SELECT column_name, column_id FROM pragma_storage_info('t') ORDER BY column_id",
            token).ToArrayAsync(token);

        await Assert.That(rows.Length).IsEqualTo(FieldCount);
        await Assert.That(rows[0][NameField]).IsEqualTo("id");
        await Assert.That(rows[0][IdField]).IsEqualTo(0);
        await Assert.That(rows[1][NameField]).IsEqualTo(LabelColumn);
        await Assert.That(rows[1][IdField]).IsEqualTo(1);
    }

    /// <summary>Joins metadata without shadowing a user-supplied candidate name.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task JoinAndCandidateCollision()
    {
        var db = new Database();
        var token = CancellationToken.None;
        await db.ExecuteSqlAsync(CreateTable, token);
        await db.ExecuteSqlAsync("INSERT INTO t VALUES (1, 'label')", token);

        var row = await db.Current.QuerySql(
            "SELECT s.column_name, s.column_id FROM t AS __storage_info_0 JOIN pragma_storage_info('t') s ON __storage_info_0.label = s.column_name",
            token).SingleAsync(token);

        await Assert.That(row[NameField]).IsEqualTo(LabelColumn);
        await Assert.That(row[IdField]).IsEqualTo(1);
    }

    /// <summary>Resolves two metadata calls independently in one query.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TwoSources()
    {
        var db = new Database();
        var token = CancellationToken.None;
        await db.ExecuteSqlAsync(CreateTable, token);
        await db.ExecuteSqlAsync("CREATE TABLE u (id INT PRIMARY KEY, value TEXT)", token);
        await db.ExecuteSqlAsync("INSERT INTO t VALUES (1, 'x')", token);
        await db.ExecuteSqlAsync("INSERT INTO u VALUES (1, 'y')", token);

        var row = await db.Current.QuerySql(
            "SELECT a.column_name AS left_name, b.column_name AS right_name FROM pragma_storage_info('t') a "
            + "JOIN pragma_storage_info('u') b ON a.column_id = b.column_id WHERE a.column_id = 1",
            token).SingleAsync(token);

        await Assert.That(row["left_name"]).IsEqualTo(LabelColumn);
        await Assert.That(row["right_name"]).IsEqualTo("value");
    }

    /// <summary>Preserves literal text and accepts mixed case and comments around a source.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LiteralsCaseAndComments()
    {
        var db = new Database();
        var token = CancellationToken.None;
        await db.ExecuteSqlAsync(CreateTable, token);
        await db.ExecuteSqlAsync("INSERT INTO t VALUES (1, 'x')", token);

        var row = await db.Current.QuerySql(
            "SELECT 'FROM pragma_storage_info(''missing'')' AS text, column_name FrOm/* gap */PrAgMa_StOrAgE_InFo('t') WHERE column_id = 1 -- tail",
            token).SingleAsync(token);

        await Assert.That(row["text"]).IsEqualTo("FROM pragma_storage_info('missing')");
        await Assert.That(row[NameField]).IsEqualTo(LabelColumn);
    }
}
