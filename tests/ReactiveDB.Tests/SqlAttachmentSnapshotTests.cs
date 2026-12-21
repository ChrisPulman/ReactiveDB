// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises snapshot lifetime for attached SQL catalogs.</summary>
public sealed class SqlAttachmentSnapshotTests
{
    /// <summary>Alias used by the fixture.</summary>
    private const string Alias = "archive";

    /// <summary>Query used by the fixture.</summary>
    private const string Query = "SELECT i FROM archive.t";

    /// <summary>Current value used by the fixture.</summary>
    private const long CurrentValue = 2L;

    /// <summary>Rebinding an alias does not change a query captured before detachment.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task QuerySql_DetachAndRebind_PreservesCapturedCatalog()
    {
        var first = await CreateAsync("1");
        var second = await CreateAsync("2");
        await using var connection = new DatabaseConnection(new Database());
        await connection.AttachAsync(Alias, first, false, CancellationToken.None);
        var captured = connection.QuerySql(Query, CancellationToken.None);

        await connection.DetachAsync(Alias, CancellationToken.None);
        await connection.AttachAsync(Alias, second, false, CancellationToken.None);

        var previous = await captured.SingleAsync(CancellationToken.None);
        var current = await connection.QuerySql(Query, CancellationToken.None).SingleAsync(CancellationToken.None);
        await Assert.That(Convert.ToInt64(previous["i"])).IsEqualTo(1L);
        await Assert.That(Convert.ToInt64(current["i"])).IsEqualTo(CurrentValue);
    }

    /// <summary>Captured rows retain their contents after writes and connection disposal.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task QuerySql_WriteAndDispose_PreservesCapturedRows()
    {
        var attached = await CreateAsync("1");
        var connection = new DatabaseConnection(new Database());
        IAsyncEnumerable<IReadOnlyDictionary<string, object?>> captured;
        try
        {
            await connection.AttachAsync(Alias, attached, false, CancellationToken.None);
            captured = connection.QuerySql(Query, CancellationToken.None);
            _ = await attached.ExecuteSqlAsync("UPDATE t SET i = 2", CancellationToken.None);
            var current = await connection.QuerySql(Query, CancellationToken.None).SingleAsync(CancellationToken.None);
            await Assert.That(Convert.ToInt64(current["i"])).IsEqualTo(CurrentValue);
        }
        finally
        {
            await connection.DisposeAsync();
        }

        var previous = await captured.SingleAsync(CancellationToken.None);
        await Assert.That(Convert.ToInt64(previous["i"])).IsEqualTo(1L);
    }

    /// <summary>Connections sharing a primary database retain separate attachment snapshots.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task QuerySql_IndependentConnections_KeepTheirOwnCatalogs()
    {
        var primary = new Database();
        var first = await CreateAsync("1");
        var second = await CreateAsync("2");
        await using var left = new DatabaseConnection(primary);
        await using var right = new DatabaseConnection(primary);
        await left.AttachAsync(Alias, first, false, CancellationToken.None);
        await right.AttachAsync(Alias, second, false, CancellationToken.None);
        var leftSnapshot = left.QuerySql(Query, CancellationToken.None);
        var rightSnapshot = right.QuerySql(Query, CancellationToken.None);
        await left.DetachAsync(Alias, CancellationToken.None);
        await left.AttachAsync(Alias, second, false, CancellationToken.None);

        var leftRow = await leftSnapshot.SingleAsync(CancellationToken.None);
        var rightRow = await rightSnapshot.SingleAsync(CancellationToken.None);
        await Assert.That(Convert.ToInt64(leftRow["i"])).IsEqualTo(1L);
        await Assert.That(Convert.ToInt64(rightRow["i"])).IsEqualTo(CurrentValue);
    }

    /// <summary>Creates a database containing a single integer row.</summary>
    /// <param name="value">The SQL integer literal.</param>
    /// <returns>The populated database.</returns>
    private static async Task<Database> CreateAsync(string value)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE t (i INTEGER)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync($"INSERT INTO t VALUES ({value})", CancellationToken.None);
        return database;
    }
}
