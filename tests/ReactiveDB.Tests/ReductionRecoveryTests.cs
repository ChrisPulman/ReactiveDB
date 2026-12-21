// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks durable reduction and window result metadata for CTAS tables.</summary>
public sealed class ReductionRecoveryTests
{
    /// <summary>Empty and populated reductions retain declared types through replay and checkpoints.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task RecoversReductionAndWindowTables()
    {
        using var root = new TransferRoot();
        var path = root.Combine("reductions.dbrx");
        var token = CancellationToken.None;
        await using (var database = await DatabaseFile.OpenAsync(path, new(), token))
        {
            _ = await database.ExecuteSqlAsync("CREATE TABLE source (id INTEGER, value INTEGER, label VARCHAR)", token);
            _ = await database.ExecuteSqlAsync("CREATE TABLE empty_reduction AS SELECT id, SUM(value) AS total, AVG(value) AS mean FROM source GROUP BY id", token);
            _ = await database.ExecuteSqlAsync("CREATE TABLE empty_window AS SELECT id, LAG(label) OVER (ORDER BY id) AS prior FROM source", token);
            await database.CheckpointAsync(token);
            _ = await database.ExecuteSqlAsync("INSERT INTO source VALUES (1, 2, 'first'), (2, 4, 'second')", token);
            _ = await database.ExecuteSqlAsync("CREATE TABLE populated_reduction AS SELECT SUM(value) AS total, AVG(value) AS mean FROM source", token);
            _ = await database.ExecuteSqlAsync("CREATE TABLE populated_window AS SELECT id, LAG(label) OVER (ORDER BY id) AS prior FROM source", token);
            await VerifyAsync(database.Current);
        }

        await using (var replayed = await DatabaseFile.OpenAsync(path, new(), token))
        {
            await VerifyAsync(replayed.Current);
            await replayed.CheckpointAsync(token);
        }

        await using var restored = await DatabaseFile.OpenAsync(path, new(), token);
        await VerifyAsync(restored.Current);
    }

    /// <summary>Checks empty tables, stored values and reduction and window metadata.</summary>
    /// <param name="snapshot">Recovered snapshot to inspect.</param>
    /// <returns>Verification completion.</returns>
    private static async Task VerifyAsync(DatabaseSnapshot snapshot)
    {
        await Assert.That(await TransferRoot.RowsAsync(snapshot, "SELECT * FROM empty_reduction")).IsEmpty();
        await Assert.That(await TransferRoot.RowsAsync(snapshot, "SELECT * FROM empty_window")).IsEmpty();
        await Assert.That(await TransferRoot.RowsAsync(snapshot, "SELECT total, mean FROM populated_reduction"))
            .IsEquivalentTo(["total=Int128:6;mean=Double:3;"]);
        await Assert.That(await TransferRoot.RowsAsync(snapshot, "SELECT id, prior FROM populated_window ORDER BY id"))
            .IsEquivalentTo(["id=Int32:1;prior=null;", "id=Int32:2;prior=String:first;"]);
        await VerifyTypeAsync(snapshot, "empty_reduction", "total", "HUGEINT");
        await VerifyTypeAsync(snapshot, "empty_reduction", "mean", "DOUBLE");
        await VerifyTypeAsync(snapshot, "populated_reduction", "total", "HUGEINT");
        await VerifyTypeAsync(snapshot, "populated_reduction", "mean", "DOUBLE");
        await VerifyTypeAsync(snapshot, "empty_window", "prior", "VARCHAR");
        await VerifyTypeAsync(snapshot, "populated_window", "prior", "VARCHAR");
    }

    /// <summary>Checks one persisted column type.</summary>
    /// <param name="snapshot">Catalog snapshot.</param>
    /// <param name="table">Table to describe.</param>
    /// <param name="column">Column to inspect.</param>
    /// <param name="expected">Expected SQL type.</param>
    /// <returns>Verification completion.</returns>
    private static async Task VerifyTypeAsync(DatabaseSnapshot snapshot, string table, string column, string expected)
    {
        var found = false;
        await foreach (var row in snapshot.QuerySql($"DESCRIBE {table}", CancellationToken.None))
        {
            if (!Equals(row["column_name"], column))
            {
                continue;
            }

            found = true;
            await Assert.That(row["column_type"]).IsEqualTo(expected);
        }

        await Assert.That(found).IsTrue();
    }
}
