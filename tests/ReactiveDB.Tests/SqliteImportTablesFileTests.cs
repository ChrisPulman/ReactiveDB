// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static ReactiveDB.Tests.SqlCatalogTestHelpers;

namespace ReactiveDB.Tests;

/// <summary>Checks durable inferred SQLite table migration and primary key preservation.</summary>
public sealed class SqliteImportTablesFileTests
{
    /// <summary>Inferred tables retain rows and composite primary keys after recovery.</summary>
    /// <param name="allTables">Whether an empty selection imports all user tables.</param>
    /// <param name="checkpoint">Whether to checkpoint before reopening.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(false, true)]
    [Arguments(true, false)]
    [Arguments(true, true)]
    public async Task RecoversInferredTables(bool allTables, bool checkpoint)
    {
        using var root = new TransferRoot();
        var path = root.Combine("inferred.dbrx");
        var token = CancellationToken.None;
        await using (var stream = new MemoryStream(SqliteIndexFixtures.Small()))
        await using (var source = await SqliteSnapshot.OpenAsync(stream, true, token))
        await using (var destination = await DatabaseFile.OpenAsync(path, new(), token))
        {
            string[] tables = allTables ? [] : ["events"];
            var result = await SqliteMigration.ImportTablesAsync(destination, source, tables, 1, token);
            const long expectedRows = 3;
            await Assert.That(result.Rows).IsEqualTo(expectedRows);
            await VerifyAsync(destination);
            if (checkpoint)
            {
                await destination.CheckpointAsync(token);
            }
        }

        await using var reopened = await DatabaseFile.OpenAsync(path, new(), token);
        await VerifyAsync(reopened);
        var version = reopened.Current.Version;
        await Assert.That(async () => await reopened.ExecuteSqlAsync("INSERT INTO events(value, sensor, tick) VALUES ('duplicate', 1, 1)", token))
            .Throws<InvalidOperationException>();
        await Assert.That(reopened.Current.Version).IsEqualTo(version);
        await VerifyAsync(reopened);
    }

    /// <summary>Null durable destinations are rejected before migration begins.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task RejectsNullDestination()
    {
        await using var stream = new MemoryStream(SqliteIndexFixtures.Small());
        await using var source = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        await Assert.That(async () => await SqliteMigration.ImportTablesAsync((DatabaseFile)null!, source, [], 1, CancellationToken.None))
            .Throws<ArgumentNullException>();
    }

    /// <summary>Checks inferred relation values in primary key order.</summary>
    /// <param name="database">Durable database to inspect.</param>
    /// <returns>Verification completion.</returns>
    private static async Task VerifyAsync(DatabaseFile database) =>
        await Assert.That(await ReadAsync(database.Current, "SELECT value || ':' || sensor || ':' || tick FROM events ORDER BY sensor, tick"))
            .IsEqualTo("v1:1:1,v2:1:2,v1:2:1");
}
