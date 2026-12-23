// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks zone metadata and conversions across backup restoration and journal tails.</summary>
public sealed class ZoneMetadataBackupTests
{
    /// <summary>Version result column.</summary>
    private const string VersionColumn = "version";

    /// <summary>Converted result column.</summary>
    private const string ConvertedColumn = "converted";

    /// <summary>Reads the persisted version alongside a deterministic named-zone conversion.</summary>
    private const string Query = "SELECT timezone_version() AS version, timezone('UTC', timezone('America/New_York', TIMESTAMP '2024-01-01 12:00:00')) AS converted";

    /// <summary>Restores a backup then replays a later journal entry without losing zone semantics.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task BackupAndReplayTailPreserveZoneMetadata()
    {
        var directory = Directory.CreateTempSubdirectory();
        var sourcePath = Path.Combine(directory.FullName, "source.dbrx");
        var backupPath = Path.Combine(directory.FullName, "backup.dbrx");
        try
        {
            object? version;
            object? converted;
            await using (var source = await DatabaseFile.OpenAsync(sourcePath, new(), CancellationToken.None))
            {
                _ = await source.ExecuteSqlAsync("CREATE TABLE items (id INTEGER PRIMARY KEY)", CancellationToken.None);
                var original = await source.Current.QuerySql(Query, CancellationToken.None).SingleAsync();
                version = original[VersionColumn];
                converted = original[ConvertedColumn];
                await Assert.That(version).IsNotNull();
                var expected = DateTime.Parse("2024-01-01 17:00:00", System.Globalization.CultureInfo.InvariantCulture);
                await Assert.That(converted).IsEqualTo(expected);
                await DatabaseBackup.WriteAsync(source.Current, backupPath, new(), CancellationToken.None);
            }

            await using (var restored = await DatabaseFile.OpenAsync(backupPath, new(), CancellationToken.None))
            {
                var row = await restored.Current.QuerySql(Query, CancellationToken.None).SingleAsync();
                await Assert.That(row[VersionColumn]).IsEqualTo(version);
                await Assert.That(row[ConvertedColumn]).IsEqualTo(converted);
                _ = await restored.ExecuteSqlAsync("INSERT INTO items VALUES (1)", CancellationToken.None);
            }

            await using var replayed = await DatabaseFile.OpenAsync(backupPath, new(), CancellationToken.None);
            var after = await replayed.Current.QuerySql(Query, CancellationToken.None).SingleAsync();
            await Assert.That(after[VersionColumn]).IsEqualTo(version);
            await Assert.That(after[ConvertedColumn]).IsEqualTo(converted);
            var tail = await replayed.Current.QuerySql("SELECT id FROM items", CancellationToken.None).SingleAsync();
            await Assert.That(tail["id"]).IsEqualTo(1);
        }
        finally
        {
            directory.Delete(true);
        }
    }
}
