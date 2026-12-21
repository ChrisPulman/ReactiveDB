// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks imported foreign-key rollback and selection boundaries.</summary>
public sealed class SqliteImportOrphanTests
{
    /// <summary>Source table name.</summary>
    private const string ChildrenName = "children";

    /// <summary>Source table name.</summary>
    private const string ParentsName = "parents";

    /// <summary>Rejects orphaned rows without publishing either selected table.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task MemoryOrphanRollsBack()
    {
        var token = CancellationToken.None;
        await using var stream = SqliteRelationalFixture.Open(true);
        await using var source = await SqliteSnapshot.OpenAsync(stream, true, token);
        var destination = new Database();
        _ = await destination.ExecuteSqlAsync("CREATE TABLE sentinel AS SELECT 42 AS value", token);
        var before = destination.Current;
        await Assert.That(async () => await SqliteMigration.ImportTablesAsync(destination, source, [ParentsName, ChildrenName], 1, token))
            .Throws<InvalidOperationException>();
        await Assert.That(destination.Current).IsSameReferenceAs(before);
        await CheckSentinelAsync(destination.Current, token);
    }

    /// <summary>Rejects a corrupt source whose data violates the declared composite unique key across batches.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task DuplicateCompositeKeyRollsBack()
    {
        var token = CancellationToken.None;
        await using var stream = SqliteRelationalFixture.Open();

        // The second parent stores region eu followed by the one-byte serial 11. Duplicate the first parent's serial 10.
        var bytes = stream.GetBuffer();
        var offset = bytes.AsSpan(0, checked((int)stream.Length)).IndexOf("betaeu\u000b"u8);
        await Assert.That(offset).IsGreaterThanOrEqualTo(0);
        bytes[offset + "betaeu"u8.Length] = (byte)'\n';
        await using var source = await SqliteSnapshot.OpenAsync(stream, true, token);
        var destination = new Database();
        var before = destination.Current;
        await Assert.That(async () => await SqliteMigration.ImportTablesAsync(destination, source, [], 1, token))
            .Throws<InvalidOperationException>();
        await Assert.That(destination.Current).IsSameReferenceAs(before);
    }

    /// <summary>Durable rollback retains the original catalog after reopening.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task FileOrphanRollsBackAndRecovers()
    {
        using var root = new TransferRoot();
        var path = root.Combine("orphan.dbrx");
        var token = CancellationToken.None;
        await using var stream = SqliteRelationalFixture.Open(true);
        await using var source = await SqliteSnapshot.OpenAsync(stream, true, token);
        long version;
        await using (var destination = await DatabaseFile.OpenAsync(path, new(), token))
        {
            _ = await destination.ExecuteSqlAsync("CREATE TABLE sentinel AS SELECT 42 AS value", token);
            var before = destination.Current;
            version = before.Version;
            await Assert.That(async () => await SqliteMigration.ImportTablesAsync(destination, source, [ParentsName, ChildrenName], 1, token))
                .Throws<InvalidOperationException>();
            await Assert.That(destination.Current).IsSameReferenceAs(before);
            await CheckSentinelAsync(destination.Current, token);
        }

        await using var reopened = await DatabaseFile.OpenAsync(path, new(), token);
        await Assert.That(reopened.Current.Version).IsEqualTo(version);
        await CheckSentinelAsync(reopened.Current, token);
    }

    /// <summary>Unselected source parents never bind to an unrelated destination table.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ChildOnlySelectionSkipsForeignKey()
    {
        var token = CancellationToken.None;
        await using var stream = SqliteRelationalFixture.Open(true);
        await using var source = await SqliteSnapshot.OpenAsync(stream, true, token);
        var destination = new Database();
        _ = await destination.ExecuteSqlAsync("CREATE TABLE parents (id INTEGER PRIMARY KEY)", token);
        _ = await SqliteMigration.ImportTablesAsync(destination, source, [ChildrenName], 1, token);
        await Assert.That(await destination.Current.QuerySql("SELECT * FROM children", token).AnyAsync()).IsTrue();
        _ = await destination.ExecuteSqlAsync("INSERT INTO children VALUES (999999,999999,'unrelated')", token);
        await Assert.That(await destination.Current.QuerySql("SELECT * FROM parents", token).AnyAsync()).IsFalse();
    }

    /// <summary>Checks existing rows and absence of partially imported tables.</summary>
    /// <param name="snapshot">Destination state.</param>
    /// <param name="token">Read cancellation.</param>
    /// <returns>Completion.</returns>
    private static async Task CheckSentinelAsync(DatabaseSnapshot snapshot, CancellationToken token)
    {
        const int sentinel = 42;
        await Assert.That(snapshot.Names).DoesNotContain(ParentsName);
        await Assert.That(snapshot.Names).DoesNotContain(ChildrenName);
        var row = await snapshot.QuerySql("SELECT value FROM sentinel", token).SingleAsync(token);
        await Assert.That(row["value"]).IsEqualTo(sentinel);
    }
}
