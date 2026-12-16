// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises recovery and transactional changes of SQL views.</summary>
public sealed class SqlViewFileTests
{
    /// <summary>Source schema.</summary>
    private const string Schema = "CREATE TABLE items (id INT PRIMARY KEY, quantity INT)";

    /// <summary>Initial rows.</summary>
    private const string Seed = "INSERT INTO items VALUES (1, 10), (2, 20)";

    /// <summary>View projection.</summary>
    private const string ReadSelected = "SELECT item_id, amount FROM selected";

    /// <summary>Item identifier.</summary>
    private const string Item = "item_id";

    /// <summary>Quantity field.</summary>
    private const string Amount = "amount";

    /// <summary>Expected pair size.</summary>
    private const int Pair = 2;

    /// <summary>New table identifier.</summary>
    private const int Third = 3;

    /// <summary>Original quantity.</summary>
    private const int Initial = 10;

    /// <summary>Second quantity.</summary>
    private const int Second = 20;

    /// <summary>First updated quantity.</summary>
    private const int Updated = 30;

    /// <summary>Latest quantity.</summary>
    private const int Latest = 40;

    /// <summary>Checks the source labels of renamed dynamic columns after recovery.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task PivotSchemaSurvivesRecovery() => WithPathAsync(static async path =>
    {
        var token = CancellationToken.None;
        const string read = "SELECT * FROM totals";
        await using (var database = await DatabaseFile.OpenAsync(path, new(), token))
        {
            _ = await database.ExecuteSqlAsync(Schema, token);
            _ = await database.ExecuteSqlAsync(Seed, token);
            _ = await database.ExecuteSqlAsync("CREATE VIEW totals (first_id, second_id) AS PIVOT items ON id USING SUM(quantity)", token);
        }

        await using (var database = await DatabaseFile.OpenAsync(path, new(), token))
        {
            var row = await database.Current.QuerySql(read, token).SingleAsync(token);
            await Assert.That(row["second_id"]).IsEqualTo((decimal)Second);
            await database.CheckpointAsync(token);
        }

        await using var restored = await DatabaseFile.OpenAsync(path, new(), token);
        _ = await restored.ExecuteSqlAsync("DELETE FROM items WHERE id = 2", token);
        _ = await restored.ExecuteSqlAsync("INSERT INTO items VALUES (3,30)", token);
        await Assert.That(async () => await restored.Current.QuerySql(read, token).CountAsync(token)).Throws<FormatException>();
    });

    /// <summary>Views and their dependencies survive replay and checkpoint while reflecting current table rows.</summary>
    /// <returns>The test task.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task NestedViewsSurviveReplayAndCheckpoint() => WithPathAsync(static async path =>
    {
        var token = CancellationToken.None;
        await using (var database = await DatabaseFile.OpenAsync(path, new(), token))
        {
            _ = await database.ExecuteSqlAsync(Schema, token);
            _ = await database.ExecuteSqlAsync(Seed, token);
            _ = await database.ExecuteSqlAsync("CREATE VIEW inventory (item_id, amount) AS SELECT id, quantity FROM items", token);
            _ = await database.ExecuteSqlAsync("CREATE VIEW selected AS SELECT item_id, amount FROM inventory WHERE item_id = 1", token);
        }

        await using (var database = await DatabaseFile.OpenAsync(path, new(), token))
        {
            await AssertSelectedAsync(database, Initial);
            _ = await database.ExecuteSqlAsync("UPDATE items SET quantity = 30 WHERE id = 1", token);
            await AssertSelectedAsync(database, Updated);
            await database.CheckpointAsync(token);
        }

        await using (var database = await DatabaseFile.OpenAsync(path, new(), token))
        {
            await AssertSelectedAsync(database, Updated);
            _ = await database.ExecuteSqlAsync("UPDATE items SET quantity = 40 WHERE id = 1", token);
            _ = await database.ExecuteSqlAsync("ALTER VIEW selected RENAME TO remaining", token);
        }

        await using var restored = await DatabaseFile.OpenAsync(path, new(), token);
        var remaining = await restored.Current.QuerySql("SELECT * FROM remaining", token).SingleAsync(token);
        await Assert.That(remaining[Amount]).IsEqualTo(Latest);
        await Assert.That(restored.Current.Names).DoesNotContain("selected");
    });

    /// <summary>Replacement and drop operations replay correctly, including reuse of a view name for a table.</summary>
    /// <returns>The test task.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ReplaceDropAndReuseSurviveRecovery() => WithPathAsync(static async path =>
    {
        var token = CancellationToken.None;
        await using (var database = await DatabaseFile.OpenAsync(path, new(), token))
        {
            _ = await database.ExecuteSqlAsync(Schema, token);
            _ = await database.ExecuteSqlAsync(Seed, token);
            _ = await database.ExecuteSqlAsync("CREATE VIEW selected AS SELECT id AS item_id, quantity AS amount FROM items WHERE id = 1", token);
            await database.CheckpointAsync(token);
            _ = await database.ExecuteSqlAsync("CREATE OR REPLACE VIEW selected AS SELECT id AS item_id, quantity AS amount FROM items WHERE id = 2", token);
        }

        await using (var database = await DatabaseFile.OpenAsync(path, new(), token))
        {
            var rows = await database.Current.QuerySql(ReadSelected, token).ToArrayAsync();
            await Assert.That(rows.Length).IsEqualTo(1);
            await Assert.That(rows[0][Item]).IsEqualTo(Pair);
            await Assert.That(rows[0][Amount]).IsEqualTo(Second);
            await database.CheckpointAsync(token);
        }

        await using (var database = await DatabaseFile.OpenAsync(path, new(), token))
        {
            var rows = await database.Current.QuerySql(ReadSelected, token).ToArrayAsync();
            await Assert.That(rows.Length).IsEqualTo(1);
            await Assert.That(rows[0][Item]).IsEqualTo(Pair);
            await Assert.That(rows[0][Amount]).IsEqualTo(Second);
            _ = await database.ExecuteSqlAsync("DROP VIEW selected", token);
            _ = await database.ExecuteSqlAsync("CREATE TABLE selected (id INT PRIMARY KEY)", token);
            _ = await database.ExecuteSqlAsync("INSERT INTO selected VALUES (3)", token);
        }

        await using (var database = await DatabaseFile.OpenAsync(path, new(), token))
        {
            var rows = await database.Current.QuerySql("SELECT id FROM selected", token).ToArrayAsync();
            await Assert.That(rows.Length).IsEqualTo(1);
            await Assert.That(rows[0]["id"]).IsEqualTo(Third);
            await database.CheckpointAsync(token);
        }

        await using var restored = await DatabaseFile.OpenAsync(path, new(), token);
        var tableRows = await restored.Current.QuerySql("SELECT id FROM selected", token).ToArrayAsync();
        await Assert.That(tableRows.Length).IsEqualTo(1);
        await Assert.That(tableRows[0]["id"]).IsEqualTo(Third);
    });

    /// <summary>Failed transactions do not persist view creation, replacement, or drop.</summary>
    /// <returns>The test task.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ViewChangesRollBack() => WithPathAsync(static async path =>
    {
        var token = CancellationToken.None;
        await using (var database = await DatabaseFile.OpenAsync(path, new(), token))
        {
            _ = await database.ExecuteSqlAsync(Schema, token);
            _ = await database.ExecuteSqlAsync(Seed, token);
            _ = await database.ExecuteSqlAsync("CREATE VIEW selected AS SELECT id AS item_id, quantity AS amount FROM items WHERE id = 1", token);
            _ = await database.ExecuteSqlAsync("CREATE VIEW retained AS SELECT id FROM items", token);
            await database.CheckpointAsync(token);
            await Assert.That(async () => await database.WriteAsync(
                static async (transaction, cancellationToken) =>
                {
                    _ = await transaction.ExecuteSqlAsync("CREATE OR REPLACE VIEW selected AS SELECT id AS item_id, quantity AS amount FROM items WHERE id = 2", cancellationToken);
                    _ = await transaction.ExecuteSqlAsync("DROP VIEW retained", cancellationToken);
                    _ = await transaction.ExecuteSqlAsync("CREATE VIEW transient AS SELECT id FROM items", cancellationToken);
                    throw new OperationCanceledException("Rollback test");
                },
                token)).Throws<OperationCanceledException>();
            await AssertSelectedAsync(database, Initial);
        }

        await using var restored = await DatabaseFile.OpenAsync(path, new(), token);
        await AssertSelectedAsync(restored, Initial);
        var retained = await restored.Current.QuerySql("SELECT id FROM retained ORDER BY id", token).ToArrayAsync();
        await Assert.That(retained.Length).IsEqualTo(Pair);
        _ = await restored.ExecuteSqlAsync("CREATE TABLE transient (id INT PRIMARY KEY)", token);
        _ = await restored.ExecuteSqlAsync("INSERT INTO transient VALUES (3)", token);
        var created = await restored.Current.QuerySql("SELECT id FROM transient", token).ToArrayAsync();
        await Assert.That(created.Length).IsEqualTo(1);
        await Assert.That(created[0]["id"]).IsEqualTo(Third);
    });

    /// <summary>Checks a view's aliased columns and current row values.</summary>
    /// <param name="database">The open database.</param>
    /// <param name="amount">Expected quantity.</param>
    /// <returns>The assertion task.</returns>
    private static async Task AssertSelectedAsync(DatabaseFile database, int amount)
    {
        var rows = await database.Current.QuerySql(ReadSelected, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0][Item]).IsEqualTo(1);
        await Assert.That(rows[0][Amount]).IsEqualTo(amount);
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
