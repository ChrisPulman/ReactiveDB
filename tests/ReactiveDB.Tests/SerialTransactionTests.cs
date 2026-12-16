// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks multi-table transactions against a seeded serial model.</summary>
public sealed class SerialTransactionTests
{
    /// <summary>Applies deterministic transfers and rejects partially staged changes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SeededTransfers()
    {
        const int seed = 197;
        const int operations = 32;
        const int initial = 100;
        const int tables = 2;
        var expected = initial;
        var directory = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        _ = Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "model.dbrx");
        try
        {
            await using (var database = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
            {
                _ = await database.ExecuteSqlAsync("CREATE TABLE a (id INTEGER PRIMARY KEY, balance INTEGER CHECK (balance >= 0))", CancellationToken.None);
                _ = await database.ExecuteSqlAsync("CREATE TABLE b (id INTEGER PRIMARY KEY, balance INTEGER CHECK (balance >= 0))", CancellationToken.None);
                _ = await database.ExecuteSqlAsync("INSERT INTO a VALUES (1,100)", CancellationToken.None);
                _ = await database.ExecuteSqlAsync("INSERT INTO b VALUES (1,100)", CancellationToken.None);
                for (var i = 0; i < operations; i++)
                {
                    const int cycle = 9;
                    var delta = ((i * seed) % cycle) + 1;
                    using var cancellation = new CancellationTokenSource();
                    if (delta <= expected && i % tables == 0)
                    {
                        _ = await database.WriteAsync(
                            async (transaction, token) =>
                            {
                                _ = await transaction.ExecuteSqlAsync($"UPDATE a SET balance = balance - {delta}", token);
                                _ = await transaction.ExecuteSqlAsync($"UPDATE b SET balance = balance + {delta}", token);
                            },
                            CancellationToken.None);
                        expected -= delta;
                    }
                    else
                    {
                        await Assert.That(async () => await database.WriteAsync(
                            async (transaction, token) =>
                            {
                                _ = await transaction.ExecuteSqlAsync("UPDATE b SET balance = balance + 1", token);
                                await cancellation.CancelAsync();
                            },
                            cancellation.Token)).Throws<OperationCanceledException>();
                    }

                    await CheckBalancesAsync(database.Current, expected, (initial * tables) - expected);
                }

                await database.CheckpointAsync(CancellationToken.None);
            }

            await using var recovered = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
            await CheckBalancesAsync(recovered.Current, expected, (initial * tables) - expected);
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    /// <summary>Rejects both sides of a transfer if a later integrity check fails.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ConstraintRollback()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE left_rows (id INTEGER PRIMARY KEY)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("CREATE TABLE right_rows (id INTEGER PRIMARY KEY)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("INSERT INTO right_rows VALUES (1)", CancellationToken.None);
        var before = database.Current.Version;
        await Assert.That(async () => await database.WriteAsync(
            static async (transaction, token) =>
            {
                _ = await transaction.ExecuteSqlAsync("INSERT INTO left_rows VALUES (1)", token);
                _ = await transaction.ExecuteSqlAsync("INSERT INTO right_rows VALUES (1)", token);
            },
            CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(database.Current.Version).IsEqualTo(before);
        var count = await database.Current.QuerySql("SELECT COUNT(*) AS n FROM left_rows", CancellationToken.None).SingleAsync();
        await Assert.That(count["n"]).IsEqualTo(0L);
    }

    /// <summary>Races a two-table write with an independent commit or disposal before publication.</summary>
    /// <param name="dispose">Close the database while the transfer is staged.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task InterruptedTransfer(bool dispose)
    {
        var directory = Directory.CreateTempSubdirectory();
        var path = Path.Combine(directory.FullName, "race.dbrx");
        try
        {
            await using (var file = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
            {
                _ = await file.ExecuteSqlAsync("CREATE TABLE a AS SELECT 1 AS balance", CancellationToken.None);
                _ = await file.ExecuteSqlAsync("CREATE TABLE b AS SELECT 0 AS balance", CancellationToken.None);
                var staged = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(1));
                var writing = file.WriteAsync(
                    async (transaction, token) =>
                    {
                        _ = await transaction.ExecuteSqlAsync("UPDATE a SET balance = 0", token);
                        _ = await transaction.ExecuteSqlAsync("UPDATE b SET balance = 1", token);
                        staged.SetResult();
                        await release.Task.WaitAsync(token);
                    },
                    deadline.Token).AsTask();
                await staged.Task.WaitAsync(deadline.Token);
                await CheckBalancesAsync(file.Current, 1, 0);
                if (dispose)
                {
                    await file.DisposeAsync();
                    release.SetResult();
                    await Assert.That(async () => await writing.WaitAsync(deadline.Token)).Throws<ObjectDisposedException>();
                }
                else
                {
                    _ = await file.ExecuteSqlAsync("UPDATE a SET balance = 2", deadline.Token);
                    release.SetResult();
                    await Assert.That(async () => await writing.WaitAsync(deadline.Token)).Throws<InvalidOperationException>();
                }
            }

            const int winningBalance = 2;
            await using var reopened = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
            await CheckBalancesAsync(reopened.Current, dispose ? 1 : winningBalance, 0);
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>Compares a single published snapshot with the serial model.</summary>
    /// <param name="snapshot">Atomic view.</param>
    /// <param name="first">Expected first balance.</param>
    /// <param name="second">Expected second balance.</param>
    /// <returns>Completion.</returns>
    private static async Task CheckBalancesAsync(DatabaseSnapshot snapshot, int first, int second)
    {
        const string column = "balance";
        var left = await snapshot.QuerySql("SELECT balance FROM a", CancellationToken.None).SingleAsync();
        var right = await snapshot.QuerySql("SELECT balance FROM b", CancellationToken.None).SingleAsync();
        await Assert.That(left[column]).IsEqualTo(first);
        await Assert.That(right[column]).IsEqualTo(second);
    }
}
