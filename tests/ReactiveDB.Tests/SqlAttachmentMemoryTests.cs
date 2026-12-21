// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises SQL control and mutations against in-memory attached catalogs.</summary>
public sealed class SqlAttachmentMemoryTests
{
    /// <summary>Attach used by the fixture.</summary>
    private const string Attach = "ATTACH ':memory:' AS scratch";

    /// <summary>Value column used by the fixture.</summary>
    private const string ValueColumn = "value";

    /// <summary>Checks qualified DDL and DML and that unqualified names remain in the primary catalog.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task MemoryCatalogSupportsQualifiedDdlAndDml()
    {
        await using var connection = new DatabaseConnection(new Database());
        await Assert.That(await connection.ExecuteSqlAsync(Attach, CancellationToken.None)).IsEqualTo(0L);
        _ = await connection.ExecuteSqlAsync("CREATE TABLE items (id INTEGER PRIMARY KEY, value VARCHAR)", CancellationToken.None);
        _ = await connection.ExecuteSqlAsync("INSERT INTO items VALUES (1, 'primary')", CancellationToken.None);
        _ = await connection.ExecuteSqlAsync("CREATE SCHEMA scratch.reporting", CancellationToken.None);
        _ = await connection.ExecuteSqlAsync("CREATE TABLE scratch.reporting.items (id INTEGER PRIMARY KEY, value VARCHAR)", CancellationToken.None);
        _ = await connection.ExecuteSqlAsync("INSERT INTO scratch.reporting.items VALUES (1, 'attached')", CancellationToken.None);
        _ = await connection.ExecuteSqlAsync("UPDATE scratch.reporting.items SET value = 'updated' WHERE id = 1", CancellationToken.None);

        var primary = await ReadRowsAsync(connection, "SELECT value FROM items");
        var attached = await ReadRowsAsync(connection, "SELECT value FROM scratch.reporting.items");
        await Assert.That(primary.Count).IsEqualTo(1);
        await Assert.That(primary[0][ValueColumn]).IsEqualTo("primary");
        await Assert.That(attached.Count).IsEqualTo(1);
        await Assert.That(attached[0][ValueColumn]).IsEqualTo("updated");

        _ = await connection.ExecuteSqlAsync("DELETE FROM scratch.reporting.items WHERE id = 1", CancellationToken.None);
        await Assert.That((await ReadRowsAsync(connection, "SELECT id FROM scratch.reporting.items")).Count).IsEqualTo(0);
        _ = await connection.ExecuteSqlAsync("DROP TABLE scratch.reporting.items", CancellationToken.None);
        _ = await connection.ExecuteSqlAsync("DROP SCHEMA scratch.reporting", CancellationToken.None);
        await Assert.That(await connection.ExecuteSqlAsync("DETACH scratch", CancellationToken.None)).IsEqualTo(0L);
    }

    /// <summary>Checks returned values from writes to an attached catalog.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ReturningUsesAttachedCatalog()
    {
        await using var connection = new DatabaseConnection(new Database());
        _ = await connection.ExecuteSqlAsync(Attach, CancellationToken.None);
        _ = await connection.ExecuteSqlAsync("CREATE TABLE scratch.items (id INTEGER PRIMARY KEY, value VARCHAR)", CancellationToken.None);

        var inserted = await connection.ExecuteReturningAsync("INSERT INTO scratch.items VALUES (1, 'before') RETURNING id, value", CancellationToken.None);
        var updated = await connection.ExecuteReturningAsync("UPDATE scratch.items SET value = 'after' WHERE id = 1 RETURNING value", CancellationToken.None);
        var deleted = await connection.ExecuteReturningAsync("DELETE FROM scratch.items WHERE id = 1 RETURNING value", CancellationToken.None);
        await Assert.That(inserted.Count).IsEqualTo(1);
        await Assert.That(inserted[0]["id"]).IsEqualTo(1);
        await Assert.That(inserted[0][ValueColumn]).IsEqualTo("before");
        await Assert.That(updated.Count).IsEqualTo(1);
        await Assert.That(updated[0][ValueColumn]).IsEqualTo("after");
        await Assert.That(deleted.Count).IsEqualTo(1);
        await Assert.That(deleted[0][ValueColumn]).IsEqualTo("after");
    }

    /// <summary>Checks alias listing, case-insensitive lookup and duplicate rejection.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task AliasesAreCaseInsensitiveAndListedUntilDetached()
    {
        await using var connection = new DatabaseConnection(new Database());
        await Assert.That(connection.AttachedDatabases.Count).IsEqualTo(0);
        _ = await connection.ExecuteSqlAsync("ATTACH ':memory:' AS Scratch", CancellationToken.None);
        await Assert.That(connection.AttachedDatabases.Count).IsEqualTo(1);
        await Assert.That(string.Equals(connection.AttachedDatabases[0], "Scratch", StringComparison.OrdinalIgnoreCase)).IsTrue();
        await Assert.That(async () => await connection.ExecuteSqlAsync(Attach, CancellationToken.None)).Throws<InvalidOperationException>();
        _ = await connection.ExecuteSqlAsync("CREATE TABLE SCRATCH.items (id INTEGER PRIMARY KEY)", CancellationToken.None);
        _ = await connection.ExecuteSqlAsync("INSERT INTO scratch.items VALUES (1)", CancellationToken.None);
        await Assert.That((await ReadRowsAsync(connection, "SELECT id FROM ScRaTcH.items")).Count).IsEqualTo(1);
        _ = await connection.ExecuteSqlAsync("DETACH sCrAtCh", CancellationToken.None);
        await Assert.That(connection.AttachedDatabases.Count).IsEqualTo(0);
    }

    /// <summary>Checks missing aliases and unknown qualified catalogs fail.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task MissingDetachAndUnknownCatalogFail()
    {
        await using var connection = new DatabaseConnection(new Database());
        await Assert.That(async () => await connection.ExecuteSqlAsync("DETACH missing", CancellationToken.None)).Throws<KeyNotFoundException>();
        await Assert.That(async () => await ReadRowsAsync(connection, "SELECT id FROM missing.main.items")).Throws<KeyNotFoundException>();
        await Assert.That(async () => await connection.ExecuteSqlAsync("CREATE TABLE missing.main.items (id INTEGER)", CancellationToken.None)).Throws<KeyNotFoundException>();
    }

    /// <summary>Collects a query's rows.</summary>
    /// <param name="connection">The connection to query.</param>
    /// <param name="sql">The query text.</param>
    /// <returns>The query rows.</returns>
    private static async Task<List<IReadOnlyDictionary<string, object?>>> ReadRowsAsync(DatabaseConnection connection, string sql)
    {
        var rows = new List<IReadOnlyDictionary<string, object?>>();
        await foreach (var row in connection.QuerySql(sql, CancellationToken.None))
        {
            rows.Add(row);
        }

        return rows;
    }
}
