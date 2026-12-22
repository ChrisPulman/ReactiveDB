// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises storage metadata for memory catalogs.</summary>
public sealed class SqlStorageMetadataTests
{
    /// <summary>Archive Alias.</summary>
    private const string ArchiveAlias = "archive";

    /// <summary>Catalog Count.</summary>
    private const int CatalogCount = 2;

    /// <summary>Updated Count.</summary>
    private const long UpdatedCount = 3L;

    /// <summary>Pair Count.</summary>
    private const long PairCount = 2L;

    /// <summary>Field Count.</summary>
    private const int FieldCount = 9;

    /// <summary>Equivalent metadata entry points.</summary>
    private static readonly string[] Queries =
    [
        "PRAGMA metadata_info",
        "PRAGMA metadata_info()",
        "SELECT * FROM pragma_metadata_info()",
    ];

    /// <summary>Supports early disposal and cancellation during alias enumeration.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CancelStorageScan()
    {
        await using var connection = new DatabaseConnection(new Database());
        await connection.AttachAsync(ArchiveAlias, new Database(), false, CancellationToken.None);
        using var statement = new CancellationTokenSource();
        using var reader = new CancellationTokenSource();
        var query = connection.QuerySql("SELECT * FROM pragma_metadata_info()", statement.Token);
        var first = await query.FirstAsync(reader.Token);
        await Assert.That(first["database_name"]).IsEqualTo(SqlInformation.Catalog);
        await using var cursor = query.GetAsyncEnumerator(reader.Token);
        await Assert.That(await cursor.MoveNextAsync()).IsTrue();
        await reader.CancelAsync();
        await Assert.That(async () => await cursor.MoveNextAsync()).Throws<OperationCanceledException>();
    }

    /// <summary>Empty primary and attached catalogs report zero-valued long counters.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task EmptyMemoryCatalogs()
    {
        await using var connection = new DatabaseConnection(new Database());
        await connection.AttachAsync(ArchiveAlias, new Database(), false, CancellationToken.None);
        foreach (var query in Queries)
        {
            var rows = await connection.QuerySql(query, CancellationToken.None).ToArrayAsync();
            await Assert.That(rows.Length).IsEqualTo(CatalogCount);
            await CheckRowAsync(rows[0], SqlInformation.Catalog, 0L, 0L, true);
            await CheckRowAsync(rows[1], ArchiveAlias, 0L, 0L, true);
        }
    }

    /// <summary>Counts tables and rows per catalog, excludes views, and captures metadata at query time.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task CountsAndSnapshotsAreCatalogScoped()
    {
        var primary = new Database();
        var archive = new Database();
        var token = CancellationToken.None;
        _ = await primary.ExecuteSqlAsync("CREATE TABLE items (id INT)", token);
        _ = await primary.ExecuteSqlAsync("INSERT INTO items VALUES (1), (2)", token);
        _ = await primary.ExecuteSqlAsync("CREATE VIEW selected AS SELECT id FROM items", token);
        _ = await archive.ExecuteSqlAsync("CREATE TABLE items (id INT)", token);
        _ = await archive.ExecuteSqlAsync("INSERT INTO items VALUES (3)", token);
        _ = await archive.ExecuteSqlAsync("CREATE VIEW selected AS SELECT id FROM items", token);
        await using var connection = new DatabaseConnection(primary);
        await connection.AttachAsync(ArchiveAlias, archive, false, token);

        var snapshots = Array.ConvertAll(Queries, query => connection.QuerySql(query, token));
        _ = await primary.ExecuteSqlAsync("INSERT INTO items VALUES (4)", token);
        _ = await archive.ExecuteSqlAsync("CREATE TABLE more_items (id INT)", token);
        _ = await archive.ExecuteSqlAsync("INSERT INTO more_items VALUES (5), (6)", token);

        foreach (var snapshot in snapshots)
        {
            var rows = await snapshot.ToArrayAsync();
            await Assert.That(rows.Length).IsEqualTo(CatalogCount);
            await CheckRowAsync(rows[0], SqlInformation.Catalog, 1L, PairCount, false);
            await CheckRowAsync(rows[1], ArchiveAlias, 1L, 1L, false);
        }

        foreach (var query in Queries)
        {
            var rows = await connection.QuerySql(query, token).ToArrayAsync();
            await Assert.That(rows.Length).IsEqualTo(CatalogCount);
            await CheckRowAsync(rows[0], SqlInformation.Catalog, 1L, UpdatedCount, false);
            await CheckRowAsync(rows[1], ArchiveAlias, PairCount, UpdatedCount, false);
        }
    }

    /// <summary>Checks the schema, types, and logical counters of one metadata row.</summary>
    /// <param name="row">Metadata row.</param>
    /// <param name="name">Expected catalog name.</param>
    /// <param name="tables">Expected table count.</param>
    /// <param name="records">Expected row count.</param>
    /// <param name="empty">Whether all counters must be zero.</param>
    /// <returns>The assertion task.</returns>
    private static async Task CheckRowAsync(IReadOnlyDictionary<string, object?> row, string name, long tables, long records, bool empty)
    {
        await Assert.That(row.Count).IsEqualTo(FieldCount);
        await Assert.That(row["database_name"]).IsEqualTo(name);
        await Assert.That(row["format"]).IsEqualTo("Memory");
        foreach (var field in new[] { "checkpoint_bytes", "block_size", "total_blocks", "wal_bytes", "memory_bytes", "table_count", "row_count" })
        {
            await Assert.That(row[field] is long).IsTrue();
            if (empty)
            {
                await Assert.That(row[field]).IsEqualTo(0L);
            }
        }

        await Assert.That(row["table_count"]).IsEqualTo(tables);
        await Assert.That(row["row_count"]).IsEqualTo(records);
    }
}
