// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies recovery from independently pinned legacy files.</summary>
public sealed class LegacyFixtureTests
{
    /// <summary>Version following replay of the pinned segment.</summary>
    private const long ReplayedVersion = 2L;

    /// <summary>Restores the legacy checkpoint, replays its journal and persists the recovered state.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task LegacyCheckpointAndJournalSurviveCheckpoint()
    {
        var directory = Directory.CreateTempSubdirectory();
        var path = Path.Combine(directory.FullName, "legacy.dbrx");
        try
        {
            File.Copy(Fixture("legacy.dbrx"), path);
            var journal = Directory.CreateDirectory($"{path}.wal");
            File.Copy(Fixture("00000000000000000002.wal"), Path.Combine(journal.FullName, "00000000000000000002.wal"));
            await using (var database = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
            {
                await Assert.That(database.Current.Version).IsEqualTo(ReplayedVersion);
                var original = await database.Current.QuerySql("SELECT name FROM items WHERE id = 1", CancellationToken.None).SingleAsync();
                var replayed = await database.Current.QuerySql("SELECT name FROM items WHERE id = 2", CancellationToken.None).SingleAsync();
                await Assert.That(original["name"]).IsEqualTo("original");
                await Assert.That(replayed["name"]).IsEqualTo("journal");
                await database.CheckpointAsync(CancellationToken.None);
            }

            await using var reopened = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
            await Assert.That(reopened.Current.Version).IsEqualTo(ReplayedVersion);
            var row = await reopened.Current.QuerySql("SELECT name FROM items WHERE id = 2", CancellationToken.None).SingleAsync();
            await Assert.That(row["name"]).IsEqualTo("journal");
            await Assert.That(Directory.GetFiles(journal.FullName).Length).IsEqualTo(0);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>Rejects an unsupported checkpoint version with a valid checksum.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task UnknownCheckpointVersionIsRejected()
    {
        var directory = Directory.CreateTempSubdirectory();
        var path = Path.Combine(directory.FullName, "unknown.dbrx");
        try
        {
            File.Copy(Fixture("unknown.dbrx"), path);
            await Assert.That(async () =>
            {
                await using var ignored = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
            }).Throws<InvalidDataException>();
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>Locates pinned source fixtures from the test output directory.</summary>
    /// <param name="name">Fixture name.</param>
    /// <returns>Absolute fixture path.</returns>
    /// <exception cref="FileNotFoundException">The fixture cannot be found.</exception>
    internal static string Fixture(string name)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var candidate = Path.Combine(directory.FullName, "tests", "ReactiveDB.Tests", "Fixtures", "LegacyR08", name);
            if (File.Exists(candidate))
            {
                return candidate;
            }

            directory = directory.Parent;
        }

        throw new FileNotFoundException("Pinned fixture not found.", name);
    }
}
