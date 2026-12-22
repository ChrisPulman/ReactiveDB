// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static ReactiveDB.Tests.SqlCatalogTestHelpers;

namespace ReactiveDB.Tests;

/// <summary>Checks durable recovery of migrated SQLite CHECK constraints.</summary>
public sealed class SqliteNumericCheckRecoveryTests
{
    /// <summary>A numeric membership constraint survives journal replay and checkpoint recovery.</summary>
    /// <param name="checkpoint">Whether to checkpoint immediately after import.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task RecoversNumericMembershipCheck(bool checkpoint)
    {
        using var root = new TransferRoot();
        var path = root.Combine("numeric-check-recovery.dbrx");
        var token = CancellationToken.None;
        const string ddl = "CREATE TABLE readings(id INTEGER PRIMARY KEY, value INTEGER, label TEXT, CHECK(value NOT IN (id, -1)))";
        await using (var stream = SqliteCheckFixture.Open(ddl))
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
        _ = await reopened.ExecuteSqlAsync("INSERT INTO readings VALUES (3, 30, 'allowed'), (4, NULL, NULL)", token);
        await Assert.That(await ReadAsync(reopened.Current, "SELECT COUNT(*) FROM readings")).IsEqualTo("4");
        await Assert.That(await ReadAsync(reopened.Current, "SELECT value FROM readings WHERE id = 3")).IsEqualTo("30");
    }

    /// <summary>Checks retained data and atomic rejection of excluded numeric writes.</summary>
    /// <param name="database">Imported or recovered database.</param>
    /// <returns>Verification completion.</returns>
    private static async Task VerifyAsync(DatabaseFile database)
    {
        await Assert.That(await ReadAsync(database.Current, "SELECT value FROM readings ORDER BY id")).IsEqualTo("10,20");
        var snapshot = database.Current;
        await Assert.That(async () => await database.ExecuteSqlAsync("INSERT INTO readings VALUES (3, 3, 'same')", CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(async () => await database.ExecuteSqlAsync("INSERT INTO readings VALUES (3, -1, 'negative')", CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(async () => await database.ExecuteSqlAsync("UPDATE readings SET value = id WHERE id = 1", CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(database.Current).IsSameReferenceAs(snapshot);
    }
}
