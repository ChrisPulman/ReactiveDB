// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static ReactiveDB.Tests.SqlCatalogTestHelpers;

namespace ReactiveDB.Tests;

/// <summary>Exercises SQLite partial indexes through migration and file recovery.</summary>
public sealed class SqlitePartialGuardImportTests
{
    /// <summary>Checks strict migration, log replay, membership changes and checkpoint recovery.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RecoverAsync()
    {
        var token = CancellationToken.None;
        await using var stream = new MemoryStream(SqlitePartialGuardFixture.Data());
        await using var source = await SqliteSnapshot.OpenAsync(stream, true, token);
        var preview = await SqliteMigration.InspectIndexesAsync(source, [], token);
        const int expected = 2;
        await Assert.That(preview.Count).IsEqualTo(expected);
        foreach (var index in preview)
        {
            await Assert.That(index.CanRebuild).IsTrue();
        }

        await WithPathAsync(async path =>
        {
            await using (var database = await DatabaseFile.OpenAsync(path, new(), token))
            {
                _ = await SqliteMigration.ImportTablesAsync(database, source, [], 1, SqliteIndexImportMode.RequireAll, token);
            }

            await using (var database = await DatabaseFile.OpenAsync(path, new(), token))
            {
                await Assert.That(await ReadAsync(database.Current, "SELECT id FROM readings WHERE device = 'a' ORDER BY id")).IsEqualTo("1,2,4");
                const string activate = "UPDATE readings SET archived = NULL WHERE id = 2";
                await Assert.That(async () => await database.ExecuteSqlAsync(activate, token)).Throws<InvalidOperationException>();
                _ = await database.ExecuteSqlAsync("UPDATE readings SET archived = 8 WHERE id = 1", token);
                _ = await database.ExecuteSqlAsync(activate, token);
                await database.CheckpointAsync(token);
            }

            await using var reopened = await DatabaseFile.OpenAsync(path, new(), token);
            await Assert.That(await ReadAsync(reopened.Current, "SELECT id FROM readings WHERE device = 'a' AND archived IS NULL")).IsEqualTo("2");
            await Assert.That(await ReadAsync(reopened.Current, "SELECT id FROM readings WHERE tick = 42 AND archived IS NOT NULL ORDER BY id")).IsEqualTo("1,4");
            await Assert.That(await ReadAsync(reopened.Current, "SELECT sql FROM reactivedb_indexes() WHERE index_name = 'past_tick'")).Contains("WHERE archived IS NOT NULL");
        });
    }
}
