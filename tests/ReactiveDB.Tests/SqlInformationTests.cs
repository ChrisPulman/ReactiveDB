// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises schema discovery through SQL metadata relations.</summary>
public sealed class SqlInformationTests
{
    /// <summary>Reusable table definition.</summary>
    private const string CreateItems = "CREATE TABLE items (id INT PRIMARY KEY, label TEXT DEFAULT 'unnamed', note TEXT NOT NULL)";

    /// <summary>View source SQL.</summary>
    private const string Definition = "SELECT id, label FROM items";

    /// <summary>Column name output label.</summary>
    private const string ColumnName = "column_name";

    /// <summary>Ordinal output label.</summary>
    private const string Position = "ordinal_position";

    /// <summary>Nullable output label.</summary>
    private const string Nullable = "is_nullable";

    /// <summary>Type output label.</summary>
    private const string DataType = "data_type";

    /// <summary>Second column ordinal.</summary>
    private const int Second = 2;

    /// <summary>Third column ordinal.</summary>
    private const int Third = 3;

    /// <summary>Discovers normalized types, default text and key nullability.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ColumnsReflectDeclarations()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync(CreateItems, token);
        var rows = await db.Current.QuerySql(
            "SELECT column_name, ordinal_position, column_default, is_nullable, data_type FROM INFORMATION_SCHEMA.COLUMNS WHERE table_name = 'items' ORDER BY ordinal_position",
            token).ToArrayAsync(token);
        await Assert.That(rows.Length).IsEqualTo(Third);
        await Assert.That(rows[0][ColumnName]).IsEqualTo("id");
        await Assert.That(rows[0][Position]).IsEqualTo(1);
        await Assert.That(rows[0][DataType]).IsEqualTo("INTEGER");
        await Assert.That(rows[0][Nullable]).IsEqualTo("NO");
        await Assert.That(rows[1][ColumnName]).IsEqualTo("label");
        await Assert.That(rows[1][Position]).IsEqualTo(Second);
        await Assert.That(rows[1][DataType]).IsEqualTo("VARCHAR");
        await Assert.That(rows[1][Nullable]).IsEqualTo("YES");
        await Assert.That(rows[1]["column_default"]).IsEqualTo("'unnamed'");
        await Assert.That(rows[2][Position]).IsEqualTo(Third);
        await Assert.That(rows[2][Nullable]).IsEqualTo("NO");
    }

    /// <summary>Joins table and column metadata with qualified aliases.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MetadataRelationsJoin()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync(CreateItems, token);
        _ = await db.ExecuteSqlAsync("CREATE VIEW selected (item_id, item_label) AS SELECT id, label FROM items", token);
        const string sql = "SELECT t.table_name, t.table_type, c.column_name FROM information_schema.tables t "
            + "JOIN information_schema.columns c ON t.table_name = c.table_name WHERE t.table_name = 'selected' ORDER BY c.column_name";
        var rows = await db.Current.QuerySql(sql, token).ToArrayAsync(token);
        await Assert.That(rows.Length).IsEqualTo(Second);
        await Assert.That(rows[0]["table_name"]).IsEqualTo("selected");
        await Assert.That(rows[0]["table_type"]).IsEqualTo("VIEW");
        await Assert.That(rows[0][ColumnName]).IsEqualTo("item_id");
        await Assert.That(rows[1][ColumnName]).IsEqualTo("item_label");
        var views = await db.Current.QuerySql("SELECT view_definition FROM information_schema.views WHERE table_name = 'selected'", token).ToArrayAsync(token);
        await Assert.That(views.Length).IsEqualTo(1);
        await Assert.That(views[0]["view_definition"]).IsEqualTo(Definition);
    }

    /// <summary>Shows staged schema changes without modifying a pinned snapshot.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MetadataUsesTransactionAndSnapshotCatalogs()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync(CreateItems, token);
        var snapshot = db.Current;
        const string query = "SELECT table_name FROM information_schema.tables WHERE table_name = 'later'";
        _ = await db.WriteAsync(
            static async (tx, cancellation) =>
            {
                _ = await tx.ExecuteSqlAsync("CREATE TABLE later (id INT)", cancellation);
                var staged = await tx.QuerySql(query, cancellation).ToArrayAsync(cancellation);
                await Assert.That(staged.Length).IsEqualTo(1);
            },
            token);
        var previous = await snapshot.QuerySql(query, token).ToArrayAsync(token);
        var current = await db.Current.QuerySql(query, token).ToArrayAsync(token);
        await Assert.That(previous).IsEmpty();
        await Assert.That(current.Length).IsEqualTo(1);
        await Assert.That(current[0]["table_name"]).IsEqualTo("later");
    }
}
