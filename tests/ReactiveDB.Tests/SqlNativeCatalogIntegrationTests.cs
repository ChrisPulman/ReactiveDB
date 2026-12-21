// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises consistent native catalog identities and lifetime boundaries.</summary>
public sealed class SqlNativeCatalogIntegrationTests
{
    /// <summary>Shared ColumnName value.</summary>
    private const string ColumnName = "column_name";

    /// <summary>Joins schemas, relations, columns and indexes by captured object identifiers.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ObjectIdentifiersJoinWithinSnapshot()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE SCHEMA reporting", token);
        _ = await db.ExecuteSqlAsync("CREATE TABLE reporting.items (id INT, label TEXT)", token);
        _ = await db.ExecuteSqlAsync("CREATE INDEX item_label ON reporting.items (label)", token);
        const string sql = "SELECT c.column_name, c.column_index FROM reactivedb_schemas() s "
            + "JOIN reactivedb_tables() t ON s.schema_oid = t.schema_oid "
            + "JOIN reactivedb_columns() c ON t.table_oid = c.table_oid "
            + "JOIN reactivedb_indexes() i ON t.table_oid = i.table_oid "
            + "WHERE s.schema_name = 'reporting' AND t.table_name = 'items' AND c.column_name = 'id'";
        var rows = await db.Current.QuerySql(sql, token).ToArrayAsync(token);
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0][ColumnName]).IsEqualTo("id");
        await Assert.That(rows[0]["column_index"]).IsEqualTo(0);
    }

    /// <summary>Views share relation identifiers with table and column catalog records.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ViewsJoinRelationCatalog()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE items (id INT)", token);
        _ = await db.ExecuteSqlAsync("CREATE VIEW selected AS SELECT id FROM items", token);
        const string sql = "SELECT c.column_name FROM reactivedb_views() v "
            + "JOIN reactivedb_tables() t ON v.view_oid = t.table_oid "
            + "JOIN reactivedb_columns() c ON t.table_oid = c.table_oid WHERE t.table_name = 'selected'";
        var rows = await db.Current.QuerySql(sql, token).ToArrayAsync(token);
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0][ColumnName]).IsEqualTo("id");
    }

    /// <summary>Staged metadata is visible to its writer and disappears after rollback.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RollbackDiscardsStagedCatalog()
    {
        var db = new Database();
        var token = CancellationToken.None;
        const string sql = "SELECT table_name FROM reactivedb_tables() WHERE table_name = 'staged'";
        await Assert.That(async () => await db.WriteAsync(
            static async (tx, cancellation) =>
            {
                _ = await tx.ExecuteSqlAsync("CREATE TABLE staged (id INT)", cancellation);
                var rows = await tx.QuerySql(sql, cancellation).ToArrayAsync(cancellation);
                await Assert.That(rows.Length).IsEqualTo(1);
                throw new InvalidOperationException("Rollback staged catalog.");
            }, token)).Throws<InvalidOperationException>();
        var current = await db.Current.QuerySql(sql, token).ToArrayAsync(token);
        await Assert.That(current).IsEmpty();
    }

    /// <summary>A captured snapshot retains its catalog after later publication.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CaptureRemainsImmutable()
    {
        var db = new Database();
        var token = CancellationToken.None;
        var snapshot = db.Current;
        _ = await db.ExecuteSqlAsync("CREATE TABLE later (id INT)", token);
        const string sql = "SELECT column_name FROM reactivedb_columns() WHERE table_name = 'later'";
        var previous = await snapshot.QuerySql(sql, token).ToArrayAsync(token);
        var current = await db.Current.QuerySql(sql, token).ToArrayAsync(token);
        await Assert.That(previous).IsEmpty();
        await Assert.That(current.Length).IsEqualTo(1);
    }

    /// <summary>Reopening durable storage reconstructs consistent native relation identities.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DurableCatalogReopens()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        var token = CancellationToken.None;
        try
        {
            await using (var db = await DatabaseFile.OpenAsync(path, new(), token))
            {
                _ = await db.ExecuteSqlAsync("CREATE TABLE items (id INT)", token);
                _ = await db.ExecuteSqlAsync("CREATE VIEW selected AS SELECT id FROM items", token);
                await db.CheckpointAsync(token);
            }

            await using var restored = await DatabaseFile.OpenAsync(path, new(), token);
            const string sql = "SELECT c.column_name FROM reactivedb_tables() t "
                + "JOIN reactivedb_columns() c ON t.table_oid = c.table_oid WHERE t.table_name = 'selected'";
            var rows = await restored.Current.QuerySql(sql, token).ToArrayAsync(token);
            await Assert.That(rows.Length).IsEqualTo(1);
            await Assert.That(rows[0][ColumnName]).IsEqualTo("id");
        }
        finally
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, true);
            }
        }
    }

    /// <summary>Temporary and sorted user schemas keep distinct object identities.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SchemaOrdinals()
    {
        const string schemaId = "schema_oid";
        const int secondUserId = 4;
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE SCHEMA beta", token);
        _ = await db.ExecuteSqlAsync("CREATE SCHEMA alpha", token);
        _ = await db.ExecuteSqlAsync("CREATE TABLE beta.records (id INTEGER)", token);
        _ = await db.ExecuteSqlAsync("CREATE TEMP TABLE scratch (i INTEGER)", token);
        var rows = await db.Current.QuerySql("SELECT schema_oid FROM reactivedb_tables() ORDER BY schema_oid", token).ToArrayAsync(token);
        await Assert.That(rows[0][schemaId]).IsEqualTo(1);
        await Assert.That(rows[1][schemaId]).IsEqualTo(secondUserId);
        const string filter = "SELECT schema_oid FROM reactivedb_tables() WHERE table_name = 'records'";
        var filtered = await db.Current.QuerySql(filter, token).SingleAsync(token);
        await Assert.That(filtered[schemaId]).IsEqualTo(secondUserId);
    }
}
