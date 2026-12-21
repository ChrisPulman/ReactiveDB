// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks cancellation and replay of discovery over attached catalogs.</summary>
public sealed class SqlAttachmentDiscoveryCancellationTests
{
    /// <summary>Attached query used after discovery cancellation.</summary>
    private const string AttachedQuery = "SELECT id FROM scratch.reporting.items";

    /// <summary>Discovered table name field.</summary>
    private const string NameColumn = "name";

    /// <summary>Attached table name.</summary>
    private const string Items = "items";

    /// <summary>A captured query observes operation cancellation and leaves attached tables usable.</summary>
    /// <param name="sql">Discovery statement.</param>
    /// <param name="key">Output column containing the expected value.</param>
    /// <param name="expected">Value from the attached catalog.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SHOW ALL TABLES", NameColumn, Items)]
    [Arguments("SHOW DATABASES", "database_name", "scratch")]
    [Arguments("SHOW TABLES FROM scratch.reporting", NameColumn, Items)]
    public async Task OperationCancellationDoesNotDamageDiscovery(string sql, string key, string expected)
    {
        await using var connection = await CreateConnectionAsync();
        using var cancellation = new CancellationTokenSource();
        var captured = connection.QuerySql(sql, cancellation.Token);
        await cancellation.CancelAsync();
        await Assert.That(async () => await captured.ToArrayAsync()).Throws<OperationCanceledException>();
        var replay = await connection.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(replay.Length).IsGreaterThan(0);
        await Assert.That(Array.Exists(replay, row => row.TryGetValue(key, out var value) && Equals(value, expected))).IsTrue();
        var source = await connection.QuerySql(AttachedQuery, CancellationToken.None).SingleAsync();
        await Assert.That(source["id"]).IsEqualTo(1);
    }

    /// <summary>Enumerator cancellation does not poison the captured discovery sequence.</summary>
    /// <param name="sql">Discovery statement.</param>
    /// <param name="key">Output column containing the expected value.</param>
    /// <param name="expected">Value from the attached catalog.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SHOW ALL TABLES", NameColumn, Items)]
    [Arguments("SHOW DATABASES", "database_name", "scratch")]
    [Arguments("SHOW TABLES FROM scratch.reporting", NameColumn, Items)]
    public async Task EnumerationCanBeReplayedAfterCancellation(string sql, string key, string expected)
    {
        await using var connection = await CreateConnectionAsync();
        var captured = connection.QuerySql(sql, CancellationToken.None);
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        await Assert.That(async () => await captured.ToArrayAsync(cancellation.Token)).Throws<OperationCanceledException>();
        var replay = await captured.ToArrayAsync();
        await Assert.That(replay.Length).IsGreaterThan(0);
        await Assert.That(Array.Exists(replay, row => row.TryGetValue(key, out var value) && Equals(value, expected))).IsTrue();
        var source = await connection.QuerySql(AttachedQuery, CancellationToken.None).SingleAsync();
        await Assert.That(source["id"]).IsEqualTo(1);
    }

    /// <summary>Creates main and attached tables in distinct schemas.</summary>
    /// <returns>An initialized connection.</returns>
    private static async Task<DatabaseConnection> CreateConnectionAsync()
    {
        var connection = new DatabaseConnection(new Database());
        try
        {
            _ = await connection.ExecuteSqlAsync("CREATE TABLE primary_item (id INTEGER)", CancellationToken.None);
            _ = await connection.ExecuteSqlAsync("ATTACH ':memory:' AS scratch", CancellationToken.None);
            _ = await connection.ExecuteSqlAsync("CREATE SCHEMA scratch.reporting", CancellationToken.None);
            _ = await connection.ExecuteSqlAsync("CREATE TABLE scratch.reporting.items (id INTEGER)", CancellationToken.None);
            _ = await connection.ExecuteSqlAsync("INSERT INTO scratch.reporting.items VALUES (1)", CancellationToken.None);
            return connection;
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }
}
