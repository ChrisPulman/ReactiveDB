// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB;

namespace Smoke;

/// <summary>Checks compound equality keys in mutations in published applications.</summary>
internal static class CompoundMutationChecks
{
    /// <summary>Verifies joined updates and merges against cross-matching keys.</summary>
    /// <returns>A task representing the asynchronous operation.</returns>
    internal static async Task VerifyAsync()
    {
        const int secondKey = 2;
        const int thirdKey = 3;
        const int firstUnchanged = 11;
        const int secondUnchanged = 22;
        const int firstUpdated = 120;
        const int secondUpdated = 210;
        const int inserted = 310;
        var database = new Database();
        var token = CancellationToken.None;
        _ = await database.ExecuteSqlAsync("CREATE TABLE mutation_source (a INTEGER, b INTEGER, amount INTEGER)", token).ConfigureAwait(false);
        _ = await database.ExecuteSqlAsync("INSERT INTO mutation_source VALUES (1, 2, 120), (2, 1, 210), (3, 1, 310)", token).ConfigureAwait(false);
        _ = await database.ExecuteSqlAsync("CREATE TABLE update_target (a INTEGER, b INTEGER, amount INTEGER)", token).ConfigureAwait(false);
        _ = await database.ExecuteSqlAsync("INSERT INTO update_target VALUES (1, 1, 11), (1, 2, 12), (2, 1, 21), (2, 2, 22)", token).ConfigureAwait(false);
        const string update = "UPDATE update_target t SET amount = s.amount FROM mutation_source s "
            + "WHERE t.a = s.a AND t.b = s.b";
        _ = await database.ExecuteSqlAsync(update, token).ConfigureAwait(false);
        await VerifyRowsAsync(
            database,
            "update_target",
            [(1, 1, firstUnchanged), (1, secondKey, firstUpdated), (secondKey, 1, secondUpdated), (secondKey, secondKey, secondUnchanged)],
            token).ConfigureAwait(false);

        _ = await database.ExecuteSqlAsync("CREATE TABLE merge_target (a INTEGER, b INTEGER, amount INTEGER)", token).ConfigureAwait(false);
        _ = await database.ExecuteSqlAsync("INSERT INTO merge_target VALUES (1, 1, 11), (1, 2, 12), (2, 1, 21), (2, 2, 22)", token).ConfigureAwait(false);
        const string merge = "MERGE INTO merge_target t USING mutation_source s ON t.a = s.a AND t.b = s.b "
            + "WHEN MATCHED THEN UPDATE SET amount = s.amount "
            + "WHEN NOT MATCHED THEN INSERT (a, b, amount) VALUES (s.a, s.b, s.amount)";
        _ = await database.ExecuteSqlAsync(merge, token).ConfigureAwait(false);
        await VerifyRowsAsync(
            database,
            "merge_target",
            [(1, 1, firstUnchanged), (1, secondKey, firstUpdated), (secondKey, 1, secondUpdated), (secondKey, secondKey, secondUnchanged), (thirdKey, 1, inserted)],
            token).ConfigureAwait(false);
    }

    /// <summary>Compares every stored key and value in deterministic order.</summary>
    /// <param name="database">Application database.</param>
    /// <param name="table">Target table name.</param>
    /// <param name="expected">Expected ordered rows.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>A task representing the asynchronous operation.</returns>
    /// <exception cref="InvalidOperationException">The stored rows differ from the expected rows.</exception>
    private static async Task VerifyRowsAsync(Database database, string table, (int A, int B, int Amount)[] expected, CancellationToken token)
    {
        var rows = await database.Current.QuerySql($"SELECT a, b, amount FROM {table} ORDER BY a, b", token).ToArrayAsync(token).ConfigureAwait(false);
        if (rows.Length != expected.Length)
        {
            throw new InvalidOperationException($"Unexpected row count in {table}: {rows.Length}.");
        }

        for (var index = 0; index < expected.Length; index++)
        {
            var row = rows[index];
            var item = expected[index];
            if (!Equals(row["a"], item.A) || !Equals(row["b"], item.B) || !Equals(row["amount"], item.Amount))
            {
                throw new InvalidOperationException($"Unexpected row at index {index} in {table}.");
            }
        }
    }
}
