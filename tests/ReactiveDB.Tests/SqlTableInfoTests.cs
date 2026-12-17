// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks column metadata commands and relational projections.</summary>
public sealed class SqlTableInfoTests
{
    /// <summary>Column name used across projections.</summary>
    private const string Label = "label";

    /// <summary>Column alias used in metadata queries.</summary>
    private const string Field = "field";

    /// <summary>Commands preserve declaration order and constraints.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Metadata()
    {
        const int columnCount = 3;
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE stock (id INT PRIMARY KEY, label TEXT, qty INT NOT NULL DEFAULT 3)", token);
        var rows = await db.Current.QuerySql("PRAGMA table_info('stock');", token).ToArrayAsync(token);
        await Assert.That(rows.Length).IsEqualTo(columnCount);
        await Assert.That(rows[0]["cid"]).IsEqualTo(0);
        await Assert.That((bool)rows[0]["pk"]!).IsTrue();
        await Assert.That((bool)rows[0]["notnull"]!).IsTrue();
        await Assert.That(rows[1]["type"]).IsEqualTo("VARCHAR");
        await Assert.That((bool)rows[1]["pk"]!).IsFalse();
        await Assert.That((bool)rows[1]["notnull"]!).IsFalse();
        await Assert.That(rows[1]["dflt_value"]).IsNull();
        await Assert.That(rows[2]["dflt_value"]).IsEqualTo("3");
        var selected = await db.Current.QuerySql("SELECT name AS field FROM pragma_table_info('stock') WHERE cid > 0 ORDER BY cid DESC", token).ToArrayAsync(token);
        await Assert.That(selected[0][Field]).IsEqualTo("qty");
        await Assert.That(selected[1][Field]).IsEqualTo(Label);
        _ = await db.ExecuteSqlAsync("CREATE VIEW codes AS SELECT label FROM stock", token);
        var view = await db.Current.QuerySql("SELECT * FROM pragma_table_info('codes')", token).ToArrayAsync(token);
        await Assert.That(view[0]["name"]).IsEqualTo(Label);
    }

    /// <summary>Composes metadata with ordinary relations, joins and protected strings.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Relations()
    {
        var database = new Database();
        var token = CancellationToken.None;
        await database.ExecuteSqlAsync("CREATE TABLE items (id INT PRIMARY KEY, label TEXT)", token);
        await database.ExecuteSqlAsync("INSERT INTO items VALUES (1, 'label')", token);
        var snapshot = database.Current;
        var names = await snapshot.QuerySql("PRAGMA table_info(items)", token).ToArrayAsync(token);
        await Assert.That(names[1]["name"]).IsEqualTo(Label);
        var joined = await snapshot.QuerySql(
            "SELECT t.name AS field FROM items AS __table_info_0 JOIN pragma_table_info('items') t ON __table_info_0.label = t.name",
            token).SingleAsync(token);
        await Assert.That(joined[Field]).IsEqualTo(Label);
        var cte = await snapshot.QuerySql(
            "WITH meta AS (SELECT name FROM pragma_table_info('items') WHERE pk) SELECT name FROM meta",
            token).SingleAsync(token);
        await Assert.That(cte["name"]).IsEqualTo("id");
        var pair = await snapshot.QuerySql(
            "SELECT a.name AS field FROM pragma_table_info('main.items') __table_info_0 JOIN pragma_table_info('items') a ON __table_info_0.cid = a.cid WHERE a.pk",
            token).SingleAsync(token);
        await Assert.That(pair[Field]).IsEqualTo("id");
        await Assert.That(async () => await snapshot.QuerySql("PRAGMA table_info('information_schema.tables')", token).ToArrayAsync(token)).Throws<FormatException>();
        await GroupingAssertions.CheckAsync("SELECT 'FROM pragma_table_info(''ignored'')' AS sql", [["FROM pragma_table_info('ignored')"]]);
    }
}
