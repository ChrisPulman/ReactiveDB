// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies VARIANT columns through journal replay and checkpoint recovery.</summary>
public sealed class SqlVariantRecoveryTests
{
    /// <summary>Mixed scalar and nested values retain updates, deletions and typed reads.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task RecoversMixedVariantColumns()
    {
        using var root = new TransferRoot();
        var path = root.Combine("variant.dbrx");
        var token = CancellationToken.None;
        await using (var database = await DatabaseFile.OpenAsync(path, new(), token))
        {
            _ = await database.ExecuteSqlAsync("CREATE TABLE t (id INTEGER PRIMARY KEY, value VARIANT)", token);
            const string insert = "INSERT INTO t VALUES (1, CAST(7 AS VARIANT)), (2, CAST('original' AS VARIANT)), (3, CAST(true AS VARIANT)),"
                + " (4, CAST(struct_pack(items := [1, 2], name := 'nested') AS VARIANT)), (5, NULL), (6, CAST(99 AS VARIANT))";
            _ = await database.ExecuteSqlAsync(insert, token);
            await database.CheckpointAsync(token);
            _ = await database.ExecuteSqlAsync("UPDATE t SET value = CAST('updated' AS VARIANT) WHERE id = 2", token);
            _ = await database.ExecuteSqlAsync("DELETE FROM t WHERE id = 6", token);
            await VerifyAsync(database);
        }

        await using (var replayed = await DatabaseFile.OpenAsync(path, new(), token))
        {
            await VerifyAsync(replayed);
            await replayed.CheckpointAsync(token);
        }

        await using var restored = await DatabaseFile.OpenAsync(path, new(), token);
        await VerifyAsync(restored);
    }

    /// <summary>Checks both storage readers at the supported nesting limit.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task MaximumDepth()
    {
        const int depth = 32;
        using var root = new TransferRoot();
        var path = root.Combine("deep.dbrx");
        var token = CancellationToken.None;
        var nested = $"{new string('[', depth)}1{new string(']', depth)}";
        await using (var database = await DatabaseFile.OpenAsync(path, new(), token))
        {
            _ = await database.ExecuteSqlAsync("CREATE TABLE t (value VARIANT)", token);
            _ = await database.ExecuteSqlAsync($"INSERT INTO t VALUES (CAST({nested} AS VARIANT))", token);
        }

        await using (var replayed = await DatabaseFile.OpenAsync(path, new(), token))
        {
            await replayed.CheckpointAsync(token);
        }

        await using var restored = await DatabaseFile.OpenAsync(path, new(), token);
        var rows = await restored.Current.QuerySql("SELECT value FROM t", token).ToArrayAsync();
        await Assert.That(rows[0]["value"]?.ToString()).IsEqualTo(nested);
    }

    /// <summary>Checks scalar casts, nested payloads and SQL null after recovery.</summary>
    /// <param name="database">Database to inspect.</param>
    /// <returns>Verification completion.</returns>
    private static async Task VerifyAsync(DatabaseFile database)
    {
        await Assert.That(await TransferRoot.RowsAsync(database.Current, "SELECT CAST(value AS INTEGER) AS number FROM t WHERE id = 1"))
            .IsEquivalentTo(["number=Int32:7;"]);
        await Assert.That(await TransferRoot.RowsAsync(database.Current, "SELECT CAST(value AS VARCHAR) AS text FROM t WHERE id = 2"))
            .IsEquivalentTo(["text=String:updated;"]);
        await Assert.That(await TransferRoot.RowsAsync(database.Current, "SELECT CAST(value AS BOOLEAN) AS flag FROM t WHERE id = 3"))
            .IsEquivalentTo(["flag=Boolean:True;"]);
        const string nested = "SELECT variant_extract_string(value, '$.name') AS name, variant_extract_string(value, '$.items[1]') AS item FROM t WHERE id = 4";
        await Assert.That(await TransferRoot.RowsAsync(database.Current, nested))
            .IsEquivalentTo(["name=String:nested;item=String:2;"]);
        await Assert.That(await TransferRoot.RowsAsync(database.Current, "SELECT value FROM t WHERE id = 5"))
            .IsEquivalentTo(["value=null;"]);
        await Assert.That(await TransferRoot.RowsAsync(database.Current, "SELECT id FROM t WHERE id = 6")).IsEmpty();
    }
}
