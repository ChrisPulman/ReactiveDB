// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks expanded table discovery as a snapshot SQL relation.</summary>
public sealed class SqlPragmaExpandedRelationTests
{
    /// <summary>Declared types.</summary>
    private const string DeclaredTypes = "INTEGER,VARCHAR";

    /// <summary>Schema field.</summary>
    private const string SchemaField = "schema";

    /// <summary>Expanded count.</summary>
    private const int ExpandedCount = 6;

    /// <summary>Projected count.</summary>
    private const int ProjectedCount = 3;

    /// <summary>Reads all metadata from the pinned catalog, including view projections and temporary objects.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExpandedRelationUsesSnapshotMetadata()
    {
        var database = new Database();
        var token = CancellationToken.None;
        _ = await database.ExecuteBatchAsync(
            "CREATE TABLE stock (id INTEGER, label VARCHAR); "
            + "CREATE VIEW labels (code, caption) AS SELECT id, label FROM stock; "
            + "CREATE SCHEMA reporting; CREATE TABLE reporting.totals (amount BIGINT); "
            + "CREATE TEMP TABLE scratch (flag BOOLEAN)", token);
        var snapshot = database.Current;
        _ = await database.ExecuteSqlAsync("CREATE TABLE later (value INTEGER)", token);

        var rows = await snapshot.QuerySql("SELECT * FROM pragma_show_tables_expanded()", token).ToArrayAsync(token);
        var showRows = await snapshot.QuerySql("SHOW ALL TABLES", token).ToArrayAsync(token);
        var expected = new (string Schema, string Name, string Columns, string Types, bool Temporary)[]
        {
            ("main", "labels", "code,caption", DeclaredTypes, false),
            ("reporting", "totals", "amount", "BIGINT", false),
            ("main", "stock", "id,label", DeclaredTypes, false),
            ("temp", "scratch", "flag", "BOOLEAN", true),
        };
        await Assert.That(rows.Length).IsEqualTo(expected.Length);
        await Assert.That(showRows.Length).IsEqualTo(expected.Length);
        for (var index = 0; index < expected.Length; index++)
        {
            var row = rows[index];
            var item = expected[index];
            await Assert.That(row.Count).IsEqualTo(ExpandedCount);
            await Assert.That(row["database"]).IsEqualTo("reactivedb");
            await Assert.That(row[SchemaField]).IsEqualTo(item.Schema);
            await Assert.That(row["name"]).IsEqualTo(item.Name);
            await Assert.That(row["temporary"]).IsEqualTo(item.Temporary);
            await Assert.That(string.Join(',', (IReadOnlyList<string>)row["column_names"]!)).IsEqualTo(item.Columns);
            await Assert.That(string.Join(',', (IReadOnlyList<string?>)row["column_types"]!)).IsEqualTo(item.Types);
            await Assert.That(row["name"]).IsEqualTo(showRows[index]["name"]);
            await Assert.That(row[SchemaField]).IsEqualTo(showRows[index][SchemaField]);
        }

        var currentRows = await database.Current.QuerySql("SELECT * FROM pragma_show_tables_expanded()", token).ToArrayAsync(token);
        await Assert.That(currentRows.Length).IsEqualTo(expected.Length + 1);
    }

    /// <summary>Filters and projects the relation like another SQL source.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExpandedRelationSupportsProjectionAndFiltering()
    {
        var database = new Database();
        var token = CancellationToken.None;
        _ = await database.ExecuteBatchAsync(
            "CREATE TABLE stock (id INTEGER, label VARCHAR); "
            + "CREATE VIEW labels (code, caption) AS SELECT id, label FROM stock", token);
        var rows = await database.Current.QuerySql(
            "SELECT name AS relation_name, column_names, column_types FROM pragma_show_tables_expanded() WHERE name = 'labels'",
            token).ToArrayAsync(token);
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0].Count).IsEqualTo(ProjectedCount);
        await Assert.That(rows[0]["relation_name"]).IsEqualTo("labels");
        await Assert.That(string.Join(',', (IReadOnlyList<string>)rows[0]["column_names"]!)).IsEqualTo("code,caption");
        await Assert.That(string.Join(',', (IReadOnlyList<string?>)rows[0]["column_types"]!)).IsEqualTo(DeclaredTypes);
    }
}
