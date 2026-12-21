// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static ReactiveDB.Tests.SqlCatalogTestHelpers;

namespace ReactiveDB.Tests;

/// <summary>Checks durable preservation of imported relational constraints.</summary>
public sealed class SqliteImportRelationRecoveryTests
{
    /// <summary>Imported foreign and unique constraints enforce their original relationships after recovery.</summary>
    /// <param name="checkpoint">Whether to checkpoint the imported catalog before reopening.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task RecoversImportedRelationalConstraints(bool checkpoint)
    {
        using var root = new TransferRoot();
        var path = root.Combine("relations.dbrx");
        var token = CancellationToken.None;
        await using (var stream = SqliteRelationalFixture.Open())
        await using (var source = await SqliteSnapshot.OpenAsync(stream, true, token))
        await using (var database = await DatabaseFile.OpenAsync(path, new(), token))
        {
            _ = await SqliteMigration.ImportTablesAsync(database, source, [], 1, token);
            await VerifyAsync(database);
            if (checkpoint)
            {
                await database.CheckpointAsync(token);
            }
        }

        await using (var restored = await DatabaseFile.OpenAsync(path, new(), token))
        {
            await VerifyAsync(restored);
            await restored.CheckpointAsync(token);
        }

        await using var reopened = await DatabaseFile.OpenAsync(path, new(), token);
        await VerifyAsync(reopened);
        _ = await reopened.ExecuteSqlAsync("INSERT INTO children(id, parent_id, note) VALUES (4, 2, 'four')", token);
        _ = await reopened.ExecuteSqlAsync("INSERT INTO children(id, parent_id, note) VALUES (5, NULL, NULL)", token);
        await Assert.That(await ReadAsync(reopened.Current, "SELECT note FROM children WHERE id = 4")).IsEqualTo("four");
        await Assert.That(await ReadAsync(reopened.Current, "SELECT COUNT(*) FROM children")).IsEqualTo("5");
    }

    /// <summary>Checks original rows and rejected mutations without changing the committed snapshot.</summary>
    /// <param name="database">Recovered durable database.</param>
    /// <returns>Verification completion.</returns>
    private static async Task VerifyAsync(DatabaseFile database)
    {
        await Assert.That(await ReadAsync(database.Current, "SELECT code || ':' || region || ':' || serial FROM parents ORDER BY id"))
            .IsEqualTo("alpha:eu:10,beta:eu:11");
        await Assert.That(await ReadAsync(database.Current, "SELECT COUNT(*) FROM children")).IsEqualTo("3");
        await RejectAsync(database, "INSERT INTO children(id, parent_id, note) VALUES (4, 99, 'missing')");
        await RejectAsync(database, "UPDATE children SET parent_id = 99 WHERE id = 1");
        await RejectAsync(database, "DELETE FROM parents WHERE id = 1");
        await RejectAsync(database, "INSERT INTO parents VALUES (3, 'alpha', 'us', 12)");
        await RejectAsync(database, "INSERT INTO parents VALUES (3, 'gamma', 'eu', 10)");
        await RejectAsync(database, "INSERT INTO children(id, parent_id, note) VALUES (4, 2, 'one')");
        await Assert.That(await ReadAsync(database.Current, "SELECT parent_id FROM children WHERE id = 1")).IsEqualTo("1");
    }

    /// <summary>Checks atomic rejection of an imported constraint violation.</summary>
    /// <param name="database">Durable destination.</param>
    /// <param name="sql">Invalid mutation.</param>
    /// <returns>Verification completion.</returns>
    private static async Task RejectAsync(DatabaseFile database, string sql)
    {
        var snapshot = database.Current;
        await Assert.That(async () => await database.ExecuteSqlAsync(sql, CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(database.Current).IsSameReferenceAs(snapshot);
    }
}
