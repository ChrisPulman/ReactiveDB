// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks transactions of a connection that has selected a schema of its own database.</summary>
public sealed class ConnectionSchemaTransactionTests
{
    /// <summary>Starts a transaction.</summary>
    private const string Begin = "BEGIN";

    /// <summary>Stores a transaction.</summary>
    private const string Commit = "COMMIT";

    /// <summary>Reads the table of the selected schema.</summary>
    private const string Read = "SELECT id FROM t ORDER BY id";

    /// <summary>Two tables with the same name, and temporary objects of one connection.</summary>
    private const string Setup = "CREATE SCHEMA sales; CREATE TABLE t (id INTEGER); INSERT INTO t VALUES (100); USE sales; CREATE TABLE t (id INTEGER); "
        + "CREATE TEMP TABLE scratch (id INTEGER); INSERT INTO scratch VALUES (7)";

    /// <summary>Unqualified names keep their schema, new tables are found, and temporary tables take part.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task SelectedSchemaStaysInTheTransaction()
    {
        var database = new Database();
        await using var connection = new DatabaseConnection(database);
        _ = await connection.ExecuteScriptAsync(Setup, CancellationToken.None);
        foreach (var statement in new[]
        {
            Begin,
            "INSERT INTO t VALUES (1)",
            "CREATE TABLE fresh (id INTEGER)",
            "INSERT INTO fresh SELECT id FROM scratch",
            "UPDATE scratch SET id = 8",
            "INSERT INTO reactivedb.t VALUES (101)",
            "INSERT INTO reactivedb.main.t VALUES (102)",
        })
        {
            _ = await connection.ExecuteSqlAsync(statement, CancellationToken.None);
        }

        await Assert.That(await ReadAsync(connection, Read)).IsEqualTo("1");
        await Assert.That(await ReadAsync(connection, "SELECT current_schema() AS name")).IsEqualTo("sales");
        await Assert.That(await ReadAsync(connection, "SELECT id FROM reactivedb.t ORDER BY id")).IsEqualTo("100,101,102");
        _ = await connection.ExecuteSqlAsync(Commit, CancellationToken.None);
        await Assert.That(await ReadAsync(connection, "SELECT id FROM scratch")).IsEqualTo("8");
        await Assert.That(await SqlCatalogTestHelpers.ReadAsync(database.Current, "SELECT id FROM sales.fresh")).IsEqualTo("7");
        await Assert.That(await SqlCatalogTestHelpers.ReadAsync(database.Current, Read)).IsEqualTo("100,101,102");
    }

    /// <summary>A rollback restores the temporary tables together with the stored ones.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task RollbackRestoresTemporaryTables()
    {
        await using var connection = new DatabaseConnection(new Database());
        _ = await connection.ExecuteScriptAsync(Setup, CancellationToken.None);
        _ = await connection.ExecuteScriptAsync("BEGIN; DELETE FROM scratch; SAVEPOINT p; INSERT INTO scratch VALUES (9); INSERT INTO t VALUES (1); ROLLBACK TO p", CancellationToken.None);
        await Assert.That(await ReadAsync(connection, "SELECT count(*) AS n FROM scratch")).IsEqualTo("0");
        _ = await connection.ExecuteSqlAsync("ROLLBACK", CancellationToken.None);
        await Assert.That(await ReadAsync(connection, "SELECT id FROM scratch")).IsEqualTo("7");
        await Assert.That(await ReadAsync(connection, "SELECT count(*) AS n FROM t")).IsEqualTo("0");
    }

    /// <summary>An import inside the transaction does not use the selected schema, and the next statement does again.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ImportKeepsTheSelection()
    {
        using var root = new TransferRoot();
        await SqlCatalogTestHelpers.SetupAsync(root.Database, "CREATE TABLE brought (id INTEGER); INSERT INTO brought VALUES (3)");
        _ = await root.ExecuteAsync("EXPORT DATABASE 'out'");
        var database = root.Create();
        await using var connection = new DatabaseConnection(database);
        _ = await connection.ExecuteScriptAsync(Setup, CancellationToken.None);
        _ = await connection.ExecuteScriptAsync("BEGIN; IMPORT DATABASE 'out'; INSERT INTO t VALUES (1); COMMIT", CancellationToken.None);
        await Assert.That(await SqlCatalogTestHelpers.ReadAsync(database.Current, "SELECT id FROM main.brought")).IsEqualTo("3");
        await Assert.That(await SqlCatalogTestHelpers.ReadAsync(database.Current, "SELECT id FROM sales.t")).IsEqualTo("1");
    }

    /// <summary>A schema with the name of the catalog is still reached by its name.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task SchemaCanHaveTheNameOfTheCatalog()
    {
        var database = new Database();
        await SqlCatalogTestHelpers.SetupAsync(database, "CREATE TABLE t (id INTEGER); INSERT INTO t VALUES (1)");
        await Assert.That(await SqlCatalogTestHelpers.ReadAsync(database.Current, "SELECT id FROM reactivedb.t")).IsEqualTo("1");
        await SqlCatalogTestHelpers.SetupAsync(database, "CREATE SCHEMA reactivedb; CREATE TABLE reactivedb.t (id INTEGER); INSERT INTO reactivedb.t VALUES (2)");
        await Assert.That(await SqlCatalogTestHelpers.ReadAsync(database.Current, "SELECT id FROM reactivedb.t")).IsEqualTo("2");
    }

    /// <summary>A transaction still cannot start while an attached database is selected.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task AttachedDatabaseIsRefused()
    {
        await using var connection = new DatabaseConnection(new Database());
        await connection.AttachAsync("other", new Database(), false, CancellationToken.None);
        _ = await connection.ExecuteSqlAsync("USE other", CancellationToken.None);
        var error = await Assert.That(async () => await connection.ExecuteSqlAsync(Begin, CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(error!.Message).Contains("default catalog");
        _ = await connection.ExecuteSqlAsync("USE reactivedb", CancellationToken.None);
        _ = await connection.ExecuteSqlAsync(Begin, CancellationToken.None);
        await Assert.That(connection.InTransaction).IsTrue();
    }

    /// <summary>Reads the first column through the connection.</summary>
    /// <param name="connection">Connection.</param>
    /// <param name="sql">Query.</param>
    /// <returns>Comma-separated values.</returns>
    private static async Task<string> ReadAsync(DatabaseConnection connection, string sql)
    {
        var values = new List<string>();
        await foreach (var row in connection.QuerySql(sql, CancellationToken.None))
        {
            using var first = row.Values.GetEnumerator();
            _ = first.MoveNext();
            values.Add(Convert.ToString(first.Current, System.Globalization.CultureInfo.InvariantCulture)!);
        }

        return string.Join(',', values);
    }
}
