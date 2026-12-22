// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises logical storage inspection through SQL.</summary>
public sealed class SqlStorageLogicalTests
{
    /// <summary>Column Count.</summary>
    private const int ColumnCount = 2;

    /// <summary>Row Count.</summary>
    private const long RowCount = 2L;

    /// <summary>Field Count.</summary>
    private const int FieldCount = 15;

    /// <summary>Empty and populated tables expose one logical segment per column.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task StorageInfoReportsLogicalColumns()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE stock (id INTEGER, name VARCHAR)", CancellationToken.None);

        var empty = await database.Current.QuerySql("PRAGMA storage_info('stock')", CancellationToken.None).ToArrayAsync();
        await Assert.That(empty.Length).IsEqualTo(ColumnCount);
        await CheckColumn(empty[0], "id", 0, "INTEGER", 0L);
        await CheckColumn(empty[1], "name", 1, "VARCHAR", 0L);

        _ = await database.ExecuteSqlAsync("INSERT INTO stock VALUES (1, 'first'), (2, 'second')", CancellationToken.None);
        var populated = await database.Current.QuerySql("PRAGMA storage_info(stock)", CancellationToken.None).ToArrayAsync();
        await Assert.That(populated.Length).IsEqualTo(ColumnCount);
        await CheckColumn(populated[0], "id", 0, "INTEGER", RowCount);
        await CheckColumn(populated[1], "name", 1, "VARCHAR", RowCount);
    }

    /// <summary>Views do not have table storage to inspect.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task StorageInfoRejectsView()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE stock (id INTEGER)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("CREATE VIEW stock_view AS SELECT id FROM stock", CancellationToken.None);
        await Assert.That(async () => await database.Current.QuerySql("PRAGMA storage_info('stock_view')", CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }

    /// <summary>Checks the logical column range.</summary>
    /// <param name="row">Storage record.</param>
    /// <param name="name">Column name.</param>
    /// <param name="id">Column ordinal.</param>
    /// <param name="type">Declared type.</param>
    /// <param name="count">Row count.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckColumn(IReadOnlyDictionary<string, object?> row, string name, int id, string type, long count)
    {
        await Assert.That(row.Count).IsEqualTo(FieldCount);
        await Assert.That(row["row_group_id"]).IsEqualTo(0);
        await Assert.That(row["column_name"]).IsEqualTo(name);
        await Assert.That(row["column_id"]).IsEqualTo(id);
        await Assert.That(row["column_path"]).IsEqualTo($"[{id}]");
        await Assert.That(row["segment_id"]).IsEqualTo(0);
        await Assert.That(row["segment_type"]).IsEqualTo(type);
        await Assert.That(row["start"]).IsEqualTo(0L);
        await Assert.That(row["count"]).IsEqualTo(count);
        await Assert.That(row["compression"]).IsEqualTo("Uncompressed");
        await Assert.That(row["stats"]).IsNull();
        await Assert.That(row["has_updates"]).IsNull();
        await Assert.That((bool)row["persistent"]!).IsFalse();
        await Assert.That(row["block_id"]).IsNull();
        await Assert.That(row["block_offset"]).IsNull();
        await Assert.That(row["additional_block_ids"]).IsNull();
    }
}
