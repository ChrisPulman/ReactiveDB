// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;

namespace ReactiveDB.Tests;

/// <summary>Exercises recovery of SQL foreign-key constraints.</summary>
public sealed class SqlForeignFileTests
{
    /// <summary>Child count after the second commit.</summary>
    private const int ChildCount = 2;

    /// <summary>Value accepted after removing the dependency.</summary>
    private const int MissingParent = 99;

    /// <summary>Cancels at the first row batch and rebuilds all duplicate counts when retried.</summary>
    /// <returns>The test task.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task CancelledRelationRecoveryReleasesLeaseAndCanRetry() => WithPathAsync(async path =>
    {
        await using (var database = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
        {
            _ = await database.ExecuteSqlAsync("CREATE TABLE parent (id BIGINT PRIMARY KEY)", CancellationToken.None);
            _ = await database.ExecuteSqlAsync("CREATE TABLE child (id BIGINT PRIMARY KEY, parent_id BIGINT REFERENCES parent(id))", CancellationToken.None);
            _ = await database.ExecuteSqlAsync("INSERT INTO parent VALUES (1)", CancellationToken.None);
            _ = await database.ExecuteSqlAsync("INSERT INTO child SELECT i, 1 FROM generate_series(1, 600) AS t(i)", CancellationToken.None);
            await database.CheckpointAsync(CancellationToken.None);
        }

        var checkpoint = await File.ReadAllBytesAsync(path);
        using var cancellation = new CancellationTokenSource();
        await Assert.That(async () =>
        {
            await using var opened = await DatabaseFile.OpenCoreAsync(path, new(), DatabaseFile.WriteFileAsync, cancellation.Token, cancellation.Cancel);
        }).Throws<OperationCanceledException>();
        await Assert.That(cancellation.IsCancellationRequested).IsTrue();
        await Assert.That((await File.ReadAllBytesAsync(path)).SequenceEqual(checkpoint)).IsTrue();

        await using var reopened = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
        _ = await reopened.ExecuteSqlAsync("DELETE FROM child WHERE id > 1", CancellationToken.None);
        await Assert.That(async () => await reopened.ExecuteSqlAsync("DELETE FROM parent", CancellationToken.None)).Throws<InvalidOperationException>();
        _ = await reopened.ExecuteSqlAsync("DELETE FROM child", CancellationToken.None);
        await Assert.That(await reopened.ExecuteSqlAsync("DELETE FROM parent", CancellationToken.None)).IsEqualTo(1L);
    });

    /// <summary>Catalogs without relations also yield after a bounded number of tables.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task CancelsBetweenCatalogBatchesWithoutChildRows()
    {
        const int batchSize = 256;
        var table = new Table<int, int>(static row => row);
        var tables = ImmutableDictionary.CreateBuilder<string, ITableState>(StringComparer.Ordinal);
        for (var index = 0; index < batchSize; index++)
        {
            tables.Add($"table{index}", table);
        }

        using var cancellation = new CancellationTokenSource();
        var singleBatch = new DatabaseSnapshot(0, tables.ToImmutable());
        await Assert.That(await SqlRelations.RestoreAsync(singleBatch, cancellation.Token, cancellation.Cancel)).IsSameReferenceAs(singleBatch);

        tables.Add("overflow", table);
        var snapshot = new DatabaseSnapshot(0, tables.ToImmutable());
        await Assert.That(async () => await SqlRelations.RestoreAsync(snapshot, cancellation.Token, cancellation.Cancel)).Throws<OperationCanceledException>();
        await Assert.That(await SqlRelations.RestoreAsync(snapshot, CancellationToken.None)).IsSameReferenceAs(snapshot);
    }

    /// <summary>Restores foreign keys through journal replay and checkpoints.</summary>
    /// <param name="parentDefinition">The referenced key definition.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("id INT PRIMARY KEY")]
    [Arguments("id INT UNIQUE")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ForeignKeysSurviveReplayCheckpointAndDrops(string parentDefinition) => WithPathAsync(async path =>
    {
        // The child sorts before the parent, so checkpoint restore cannot rely on table order.
        await using (var database = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
        {
            _ = await database.ExecuteSqlAsync($"CREATE TABLE z_parent ({parentDefinition})", CancellationToken.None);
            _ = await database.ExecuteSqlAsync("CREATE TABLE a_child (id INT PRIMARY KEY, parent_id INT REFERENCES z_parent(id))", CancellationToken.None);
            _ = await database.ExecuteSqlAsync("INSERT INTO z_parent VALUES (1)", CancellationToken.None);
            _ = await database.ExecuteSqlAsync("INSERT INTO a_child VALUES (1, 1)", CancellationToken.None);
        }

        await using (var database = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
        {
            await AssertConstraintsAsync(database);
            await database.CheckpointAsync(CancellationToken.None);
        }

        await using (var database = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
        {
            await AssertConstraintsAsync(database);
            _ = await database.WriteAsync(
                static async (transaction, token) =>
                {
                    _ = await transaction.ExecuteSqlAsync("INSERT INTO z_parent VALUES (2)", token);
                    _ = await transaction.ExecuteSqlAsync("INSERT INTO a_child VALUES (2, 2)", token);
                },
                CancellationToken.None);
        }

        await using (var database = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
        {
            await AssertConstraintsAsync(database);
            var children = await database.Current.QuerySql("SELECT id FROM a_child ORDER BY id", CancellationToken.None).ToArrayAsync();
            await Assert.That(children.Length).IsEqualTo(ChildCount);
            _ = await database.WriteAsync(
                static async (transaction, token) =>
                {
                    _ = await transaction.ExecuteSqlAsync("DELETE FROM a_child WHERE id = 1", token);
                    _ = await transaction.ExecuteSqlAsync("DELETE FROM z_parent WHERE id = 1", token);
                },
                CancellationToken.None);
            await Assert.That(async () => await database.ExecuteSqlAsync("DROP TABLE z_parent", CancellationToken.None)).Throws<InvalidOperationException>();
            _ = await database.ExecuteSqlAsync("DROP TABLE a_child", CancellationToken.None);
            _ = await database.ExecuteSqlAsync("DROP TABLE z_parent", CancellationToken.None);
        }

        await using (var database = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
        {
            _ = await database.ExecuteSqlAsync("CREATE TABLE z_parent (id INT PRIMARY KEY)", CancellationToken.None);
            _ = await database.ExecuteSqlAsync("CREATE TABLE a_child (id INT PRIMARY KEY, parent_id INT)", CancellationToken.None);
            await Assert.That(await database.ExecuteSqlAsync("INSERT INTO a_child VALUES (1, 99)", CancellationToken.None)).IsEqualTo(1L);
        }

        await using var restored = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
        var rows = await restored.Current.QuerySql("SELECT parent_id FROM a_child", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["parent_id"]).IsEqualTo(MissingParent);
    });

    /// <summary>Checks child and parent mutations against a recovered foreign key.</summary>
    /// <param name="database">The open database.</param>
    /// <returns>The assertion task.</returns>
    private static async Task AssertConstraintsAsync(DatabaseFile database)
    {
        await Assert.That(async () => await database.ExecuteSqlAsync("INSERT INTO a_child VALUES (3, 99)", CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(async () => await database.ExecuteSqlAsync("UPDATE a_child SET parent_id = 99 WHERE id = 1", CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(async () => await database.ExecuteSqlAsync("DELETE FROM z_parent WHERE id = 1", CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(async () => await database.ExecuteSqlAsync("UPDATE z_parent SET id = 99 WHERE id = 1", CancellationToken.None)).Throws<InvalidOperationException>();
    }

    /// <summary>Runs a test with an isolated database path.</summary>
    /// <param name="action">The test action.</param>
    /// <returns>The test task.</returns>
    private static async Task WithPathAsync(Func<string, Task> action)
    {
        var directory = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        _ = Directory.CreateDirectory(directory);
        try
        {
            await action(Path.Combine(directory, "database.dbrx"));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
