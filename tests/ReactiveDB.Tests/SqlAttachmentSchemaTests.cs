// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.Tests;

/// <summary>Verifies schema-qualified objects in attached databases.</summary>
public sealed class SqlAttachmentSchemaTests
{
    /// <summary>Creates and drops an attached schema and table without changing identically named primary objects.</summary>
    /// <param name="cancellationToken">The test cancellation token.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task AttachedSchema_CreateReadAndDrop_IsolatedFromPrimary(CancellationToken cancellationToken)
    {
        var primary = new Database();
        var attached = new Database();
        await using var connection = new DatabaseConnection(primary);
        await connection.AttachAsync("archive", attached, false, cancellationToken);

        _ = await connection.ExecuteSqlAsync("CREATE SCHEMA reporting", cancellationToken);
        _ = await connection.ExecuteSqlAsync("CREATE TABLE reporting.t (i INTEGER PRIMARY KEY)", cancellationToken);
        _ = await connection.ExecuteSqlAsync("INSERT INTO reporting.t VALUES (1)", cancellationToken);
        _ = await connection.ExecuteSqlAsync("CREATE SCHEMA archive.reporting", cancellationToken);
        _ = await connection.ExecuteSqlAsync("CREATE TABLE archive.reporting.t (i INTEGER PRIMARY KEY)", cancellationToken);
        _ = await connection.ExecuteSqlAsync("INSERT INTO archive.reporting.t VALUES (7)", cancellationToken);

        await Assert.That(await ReadValueAsync(connection, "SELECT i FROM archive.reporting.t", cancellationToken)).IsEqualTo("7");
        await Assert.That(await ReadValueAsync(connection, "SELECT i FROM reporting.t", cancellationToken)).IsEqualTo("1");

        _ = await connection.ExecuteSqlAsync("DROP TABLE archive.reporting.t", cancellationToken);
        _ = await connection.ExecuteSqlAsync("DROP SCHEMA archive.reporting", cancellationToken);
        _ = await connection.ExecuteSqlAsync("CREATE SCHEMA archive.reporting", cancellationToken);
        _ = await connection.ExecuteSqlAsync("CREATE TABLE archive.reporting.t (i INTEGER PRIMARY KEY)", cancellationToken);
        _ = await connection.ExecuteSqlAsync("INSERT INTO archive.reporting.t VALUES (8)", cancellationToken);

        await Assert.That(await ReadValueAsync(connection, "SELECT i FROM archive.reporting.t", cancellationToken)).IsEqualTo("8");
        await Assert.That(await ReadValueAsync(connection, "SELECT i FROM reporting.t", cancellationToken)).IsEqualTo("1");
    }

    /// <summary>Explicit attached main schema and unqualified primary names resolve independently.</summary>
    /// <param name="cancellationToken">The test cancellation token.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task AttachedMainSchema_QualifiedTable_DoesNotShadowPrimary(CancellationToken cancellationToken)
    {
        var primary = new Database();
        var attached = new Database();
        await using var connection = new DatabaseConnection(primary);
        await connection.AttachAsync("archive", attached, false, cancellationToken);

        _ = await connection.ExecuteSqlAsync("CREATE TABLE t (i INTEGER PRIMARY KEY)", cancellationToken);
        _ = await connection.ExecuteSqlAsync("INSERT INTO t VALUES (1)", cancellationToken);
        _ = await connection.ExecuteSqlAsync("CREATE TABLE archive.main.t (i INTEGER PRIMARY KEY)", cancellationToken);
        _ = await connection.ExecuteSqlAsync("INSERT INTO archive.main.t VALUES (7)", cancellationToken);

        await Assert.That(await ReadValueAsync(connection, "SELECT i FROM archive.main.t", cancellationToken)).IsEqualTo("7");
        await Assert.That(await ReadValueAsync(connection, "SELECT i FROM archive.t", cancellationToken)).IsEqualTo("7");
        await Assert.That(await ReadValueAsync(connection, "SELECT i FROM t", cancellationToken)).IsEqualTo("1");

        _ = await connection.ExecuteSqlAsync("DROP TABLE archive.main.t", cancellationToken);
        await Assert.That(await ReadValueAsync(connection, "SELECT i FROM t", cancellationToken)).IsEqualTo("1");
    }

    /// <summary>Reads the single value in a query result.</summary>
    /// <param name="connection">Connection to query.</param>
    /// <param name="sql">Query returning one row and one column.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The value formatted using invariant culture.</returns>
    private static async Task<string?> ReadValueAsync(DatabaseConnection connection, string sql, CancellationToken cancellationToken)
    {
        var row = await connection.QuerySql(sql, cancellationToken).SingleAsync(cancellationToken);
        return Convert.ToString(row["i"], CultureInfo.InvariantCulture);
    }
}
