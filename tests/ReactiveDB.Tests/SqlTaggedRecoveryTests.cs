// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies durable SQL tuple and tagged union values.</summary>
public sealed class SqlTaggedRecoveryTests
{
    /// <summary>Structural primary key deletions replay and permit the same keys to be inserted again.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task RecoversDeletedStructuralPrimaryKeys()
    {
        const long affectedRow = 1;
        using var root = new TransferRoot();
        var path = root.Combine("structural-keys.dbrx");
        var token = CancellationToken.None;
        await using (var database = await DatabaseFile.OpenAsync(path, new(), token))
        {
            _ = await database.ExecuteSqlAsync("CREATE TABLE tuples (key TUPLE(INTEGER, VARCHAR) PRIMARY KEY, marker INTEGER)", token);
            _ = await database.ExecuteSqlAsync("CREATE TABLE unions (key UNION(i INTEGER, s VARCHAR) PRIMARY KEY, marker INTEGER)", token);
            _ = await database.ExecuteSqlAsync("INSERT INTO tuples VALUES (ROW(1, 'key'), 1)", token);
            _ = await database.ExecuteSqlAsync("INSERT INTO unions VALUES (union_value(s := 'key'), 1)", token);
            await database.CheckpointAsync(token);
            await Assert.That(await database.ExecuteSqlAsync("DELETE FROM tuples WHERE marker = 1", token)).IsEqualTo(affectedRow);
            await Assert.That(await database.ExecuteSqlAsync("DELETE FROM unions WHERE marker = 1", token)).IsEqualTo(affectedRow);
        }

        await using (var replayed = await DatabaseFile.OpenAsync(path, new(), token))
        {
            await Assert.That(await TransferRoot.RowsAsync(replayed.Current, "SELECT marker FROM tuples")).IsEmpty();
            await Assert.That(await TransferRoot.RowsAsync(replayed.Current, "SELECT marker FROM unions")).IsEmpty();
            await Assert.That(await replayed.ExecuteSqlAsync("INSERT INTO tuples VALUES (ROW(1, 'key'), 2)", token)).IsEqualTo(affectedRow);
            await Assert.That(await replayed.ExecuteSqlAsync("INSERT INTO unions VALUES (union_value(s := 'key'), 2)", token)).IsEqualTo(affectedRow);
            await replayed.CheckpointAsync(token);
        }

        await using var restored = await DatabaseFile.OpenAsync(path, new(), token);
        await Assert.That(await TransferRoot.RowsAsync(restored.Current, "SELECT key[1] AS first, key[2] AS second, marker FROM tuples"))
            .IsEquivalentTo(["first=Int32:1;second=String:key;marker=Int32:2;"]);
        await Assert.That(await TransferRoot.RowsAsync(restored.Current, "SELECT union_tag(key) AS tag, union_extract(key, 's') AS member, marker FROM unions"))
            .IsEquivalentTo(["tag=String:s;member=String:key;marker=Int32:2;"]);
    }

    /// <summary>Updates survive journal replay and subsequent checkpoint recovery.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task RecoversUpdatedTuplesAndUnionTags()
    {
        using var root = new TransferRoot();
        var path = root.Combine("tagged.dbrx");
        var token = CancellationToken.None;
        await using (var database = await DatabaseFile.OpenAsync(path, new(), token))
        {
            _ = await database.ExecuteSqlAsync("CREATE TABLE t (id INTEGER PRIMARY KEY, pair TUPLE(INTEGER, VARCHAR), choice UNION(i INTEGER, s VARCHAR))", token);
            _ = await database.ExecuteSqlAsync("INSERT INTO t VALUES (1, ROW(1, 'first'), union_value(i := 1)), (2, NULL, NULL), (3, ROW(3, NULL), union_value(s := NULL))", token);
            _ = await database.ExecuteSqlAsync("UPDATE t SET pair = ROW(7, 'updated'), choice = union_value(i := 9) WHERE id = 1", token);
            _ = await database.ExecuteSqlAsync("UPDATE t SET choice = union_value(s := 'changed') WHERE id = 1", token);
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

    /// <summary>Reads tuple elements, union labels and null members through SQL.</summary>
    /// <param name="database">Database to inspect.</param>
    /// <returns>Verification completion.</returns>
    private static async Task VerifyAsync(DatabaseFile database)
    {
        const string sql = "SELECT id, pair[1] AS first, pair[2] AS second, union_tag(choice) AS tag, union_extract(choice, 's') AS member FROM t ORDER BY id";
        await Assert.That(await TransferRoot.RowsAsync(database.Current, sql)).IsEquivalentTo(
            ["id=Int32:1;first=Int32:7;second=String:updated;tag=String:s;member=String:changed;",
             "id=Int32:2;first=null;second=null;tag=null;member=null;",
             "id=Int32:3;first=Int32:3;second=null;tag=String:s;member=null;"]);
    }
}
