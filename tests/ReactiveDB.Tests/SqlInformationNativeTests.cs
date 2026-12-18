// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises native catalog table and column projections.</summary>
public sealed class SqlInformationNativeTests
{
    /// <summary>Row estimate output field.</summary>
    private const string Estimate = "estimated_size";

    /// <summary>Number of declared fields.</summary>
    private const int FieldCount = 2;

    /// <summary>Checks counts, defaults, positions and shared object identity.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task MetadataUsesCapturedDefinitions()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE items (id INT PRIMARY KEY, label TEXT DEFAULT 'value')", token);
        _ = await db.ExecuteSqlAsync("INSERT INTO items VALUES (1, 'first')", token);
        var rows = await db.Current.QuerySql("SELECT estimated_size, column_count FROM reactivedb_tables() WHERE table_name = 'items'", token).ToArrayAsync(token);
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0][Estimate]).IsEqualTo(1L);
        await Assert.That(rows[0]["column_count"]).IsEqualTo(FieldCount);
        var columns = await db.Current.QuerySql("SELECT column_index, column_default FROM reactivedb_columns() WHERE table_name = 'items' ORDER BY column_index", token).ToArrayAsync(token);
        await Assert.That(columns[0]["column_index"]).IsEqualTo(0);
        await Assert.That(columns[1]["column_default"]).IsEqualTo("'value'");
        var joined = await db.Current.QuerySql("SELECT c.column_name FROM reactivedb_tables() t JOIN reactivedb_columns() c ON t.table_oid = c.table_oid", token).ToArrayAsync(token);
        await Assert.That(joined.Length).IsEqualTo(FieldCount);
    }

    /// <summary>Checks metadata for views and typed registrations without invented declarations.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task TypedAndViewMetadata()
    {
        var db = new Database();
        var token = CancellationToken.None;
        var definition = new TableDefinition<int, int>("typed", static id => id).WithColumn("id", static id => id);
        _ = await db.WriteAsync(
            async (transaction, cancellation) =>
        {
            _ = await transaction.Create(definition).InsertAsync([1], cancellation);
        },
            token);
        _ = await db.ExecuteSqlAsync("CREATE VIEW visible AS SELECT id FROM typed", token);
        var tables = await db.Current.QuerySql("SELECT table_name, estimated_size, sql FROM reactivedb_tables() ORDER BY table_name", token).ToArrayAsync(token);
        await Assert.That(tables.Length).IsEqualTo(FieldCount);
        await Assert.That(tables[0][Estimate]).IsEqualTo(1L);
        await Assert.That(tables[0]["sql"]).IsNull();
        await Assert.That(tables[1][Estimate]).IsNull();
        var columns = await db.Current.QuerySql("SELECT * FROM reactivedb_columns()", token).ToArrayAsync(token);
        await Assert.That(columns.Length).IsEqualTo(FieldCount);
        await Assert.That(async () => await db.Current.QuerySql("SELECT * FROM reactivedb_tables()", new(true)).ToArrayAsync(new(true)))
            .Throws<OperationCanceledException>();
    }

    /// <summary>Checks nullable and required declarations with independent cancellation scopes.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task RequiredDeclarationsAndTokenScopes()
    {
        var db = new Database();
        using var query = new CancellationTokenSource();
        using var enumeration = new CancellationTokenSource();
        _ = await db.ExecuteSqlAsync("CREATE TABLE required (value INT NOT NULL)", query.Token);
        var rows = await db.Current.QuerySql("SELECT is_nullable FROM reactivedb_columns()", query.Token).ToArrayAsync(enumeration.Token);
        await Assert.That((bool)rows[0]["is_nullable"]!).IsFalse();
    }
}
