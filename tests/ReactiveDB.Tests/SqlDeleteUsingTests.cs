// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveUI.Primitives;

namespace ReactiveDB.Tests;

/// <summary>Exercises deletes driven by another SQL relation.</summary>
public sealed class SqlDeleteUsingTests
{
    /// <summary>Destination definition.</summary>
    private const string CreateItems = "CREATE TABLE items (id INT PRIMARY KEY, category INT, label TEXT)";

    /// <summary>Source definition.</summary>
    private const string CreateSelection = "CREATE TABLE selection (category INT)";

    /// <summary>Destination rows.</summary>
    private const string InsertItems = "INSERT INTO items VALUES (1, 10, 'one'), (2, 20, 'two'), (3, NULL, 'three')";

    /// <summary>Current destination rows in key order.</summary>
    private const string ReadItems = "SELECT id, label FROM items ORDER BY id";

    /// <summary>Returned identifier label.</summary>
    private const string Id = "id";

    /// <summary>Expected number of selected rows.</summary>
    private const int Two = 2;

    /// <summary>Expected third key.</summary>
    private const int Three = 3;

    /// <summary>A cold signal deletes each matching target once even when the source contains duplicates.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task AliasedReturningAndDuplicateSource()
    {
        var database = await CreateAsync();
        var token = CancellationToken.None;
        _ = await database.ExecuteSqlAsync("INSERT INTO selection VALUES (10), (10), (NULL)", token);
        var signal = database.ExecuteReturningSignal(
            "DELETE FROM items AS i USING selection AS s WHERE i.category = s.category RETURNING i.id AS id, i.label AS label");
        var rows = await signal.CollectArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0][Id]).IsEqualTo(1);
        await Assert.That(rows[0]["label"]).IsEqualTo("one");
        await Assert.That((await signal.CollectArrayAsync()).Length).IsEqualTo(0);
        var remaining = await database.Current.QuerySql(ReadItems, token).ToArrayAsync(token);
        await Assert.That(remaining.Length).IsEqualTo(Two);
        await Assert.That(remaining[1][Id]).IsEqualTo(Three);
    }

    /// <summary>Evaluates non-equality predicates and keeps null comparisons unmatched.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NonEqualityAndNulls()
    {
        var database = await CreateAsync();
        var token = CancellationToken.None;
        _ = await database.ExecuteSqlAsync("INSERT INTO selection VALUES (15), (NULL)", token);
        var count = await database.ExecuteSqlAsync("DELETE FROM items i USING selection s WHERE i.category < s.category", token);
        await Assert.That(count).IsEqualTo(1L);
        var rows = await database.Current.QuerySql(ReadItems, token).ToArrayAsync(token);
        await Assert.That(rows.Length).IsEqualTo(Two);
        await Assert.That(rows[0][Id]).IsEqualTo(Two);
        await Assert.That(rows[1][Id]).IsEqualTo(Three);
    }

    /// <summary>Without a filter, an empty source deletes nothing and a nonempty source deletes every target.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UnfilteredSource()
    {
        var database = await CreateAsync();
        var token = CancellationToken.None;
        const string delete = "DELETE FROM items USING selection";
        await Assert.That(await database.ExecuteSqlAsync(delete, token)).IsEqualTo(0L);
        _ = await database.ExecuteSqlAsync("INSERT INTO selection VALUES (NULL)", token);
        const long expected = 3;
        await Assert.That(await database.ExecuteSqlAsync(delete, token)).IsEqualTo(expected);
        await Assert.That(await database.Current.QuerySql(ReadItems, token).ToArrayAsync(token)).IsEmpty();
    }

    /// <summary>A foreign-key failure leaves both the transaction and the committed catalog intact.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ForeignKeyFailureIsAtomic()
    {
        var database = await CreateAsync();
        var token = CancellationToken.None;
        _ = await database.ExecuteSqlAsync("CREATE TABLE links (id INT REFERENCES items(id))", token);
        _ = await database.ExecuteSqlAsync("INSERT INTO links VALUES (1)", token);
        _ = await database.ExecuteSqlAsync("INSERT INTO selection VALUES (10), (20)", token);
        _ = await database.WriteAsync(
            static async (transaction, cancellation) =>
            {
                await Assert.That(async () => await transaction.ExecuteSqlAsync(
                    "DELETE FROM items i USING selection s WHERE i.category = s.category",
                    cancellation)).Throws<InvalidOperationException>();
                var staged = await transaction.QuerySql(ReadItems, cancellation).ToArrayAsync(cancellation);
                await Assert.That(staged.Length).IsEqualTo(Three);
            },
            token);
        var rows = await database.Current.QuerySql(ReadItems, token).ToArrayAsync(token);
        await Assert.That(rows.Length).IsEqualTo(Three);
    }

    /// <summary>Recovers joined deletions after journal replay and checkpointing.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RecoveredDeletion()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(directory.FullName, "joined-delete.dbrx");
            var token = CancellationToken.None;
            await using (var file = await DatabaseFile.OpenAsync(path, new(), token))
            {
                _ = await file.ExecuteSqlAsync(CreateItems, token);
                _ = await file.ExecuteSqlAsync(CreateSelection, token);
                _ = await file.ExecuteSqlAsync(InsertItems, token);
                _ = await file.ExecuteSqlAsync("INSERT INTO selection VALUES (20)", token);
                await file.CheckpointAsync(token);
                _ = await file.ExecuteSqlAsync("DELETE FROM items i USING selection s WHERE i.category = s.category", token);
            }

            await using var restored = await DatabaseFile.OpenAsync(path, new(), token);
            var rows = await restored.Current.QuerySql(ReadItems, token).ToArrayAsync(token);
            await Assert.That(rows.Length).IsEqualTo(Two);
            await Assert.That(rows[0][Id]).IsEqualTo(1);
            await Assert.That(rows[1][Id]).IsEqualTo(Three);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>Creates a small target and an initially empty source.</summary>
    /// <returns>Prepared database.</returns>
    private static async Task<Database> CreateAsync()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync(CreateItems, CancellationToken.None);
        _ = await database.ExecuteSqlAsync(CreateSelection, CancellationToken.None);
        _ = await database.ExecuteSqlAsync(InsertItems, CancellationToken.None);
        return database;
    }
}
