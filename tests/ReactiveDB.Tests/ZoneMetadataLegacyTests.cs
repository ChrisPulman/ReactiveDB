// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks zone metadata upgrades of explicit legacy recovery payloads.</summary>
public sealed class ZoneMetadataLegacyTests
{
    /// <summary>Legacy journal segment at version three.</summary>
    private const string LegacySegment = "00000000000000000003.wal";

    /// <summary>Journal segment produced by the next commit.</summary>
    private const string NewSegment = "00000000000000000004.wal";

    /// <summary>Current bundled IANA rules version.</summary>
    private const string ZoneVersion = "2025b";

    /// <summary>The name column in the recovered table.</summary>
    private const string NameColumn = "name";

    /// <summary>The third element index.</summary>
    private const int ThirdIndex = 2;

    /// <summary>Current journal identity and checkpoint zone metadata index.</summary>
    private const int FourthIndex = 3;

    /// <summary>Current journal zone metadata index.</summary>
    private const int JournalZoneIndex = 4;

    /// <summary>Expected number of persisted rows.</summary>
    private const int RowCount = 3;

    /// <summary>Replays the old files, writes new metadata, checkpoints, and reopens all data.</summary>
    /// <param name="catalog">Whether the older payload supports catalog entries.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task LegacyCheckpointAndJournalUpgrade(bool catalog)
    {
        var directory = Directory.CreateTempSubdirectory();
        var path = Path.Combine(directory.FullName, "upgrade.dbrx");
        var token = CancellationToken.None;
        try
        {
            var checkpointTag = catalog ? "ReactiveDB/Checkpoint3" : "ReactiveDB/Checkpoint2";
            var journalTag = catalog ? "ReactiveDB/WAL2" : "ReactiveDB/WAL1";
            var previous = Guid.NewGuid();
            var replay = Guid.NewGuid();
            await WritePayloadAsync(path, $"""["{checkpointTag}",2,"{previous}",["items","id INTEGER PRIMARY KEY, name TEXT",1,[["1","checkpoint"]]]]""");
            var journal = Directory.CreateDirectory($"{path}.wal");
            var legacyPath = Path.Combine(journal.FullName, LegacySegment);
            await WritePayloadAsync(legacyPath, $"""["{journalTag}",3,"{previous}","{replay}",["items",null,2,[["2","journal"]],[]]]""");
            await Assert.That(await CatalogFormatGateTests.TagAsync(path)).IsEqualTo(checkpointTag);
            await Assert.That(await CatalogFormatGateTests.TagAsync(legacyPath)).IsEqualTo(journalTag);

            Guid committed;
            await using (var database = await DatabaseFile.OpenAsync(path, new(), token))
            {
                var initial = await database.Current.QuerySql("SELECT name FROM items ORDER BY id", token).ToArrayAsync();
                await Assert.That(initial.Length).IsEqualTo(ThirdIndex);
                await Assert.That(initial[0][NameColumn]).IsEqualTo("checkpoint");
                await Assert.That(initial[1][NameColumn]).IsEqualTo("journal");
                await Assert.That(database.Current.CommitId).IsEqualTo(replay);
                _ = await database.ExecuteSqlAsync("INSERT INTO items VALUES (3,'after')", token);
                committed = database.Current.CommitId;
                using var segment = await JournalFiles.ReadAsync(Path.Combine(journal.FullName, NewSegment), token);
                var record = segment.RootElement;
                await Assert.That(record[0].GetString()).IsEqualTo("ReactiveDB/WAL3");
                await Assert.That(record[ThirdIndex].GetGuid()).IsEqualTo(replay);
                await Assert.That(record[FourthIndex].GetGuid()).IsEqualTo(committed);
                await Assert.That(record[JournalZoneIndex].GetString()).IsEqualTo(ZoneVersion);
            }

            await using (var replayed = await DatabaseFile.OpenAsync(path, new(), token))
            {
                await AssertRowsAsync(replayed.Current);
                await Assert.That(replayed.Current.CommitId).IsEqualTo(committed);
                await replayed.CheckpointAsync(token);
            }

            using (var checkpoint = await JournalFiles.ReadAsync(path, token))
            {
                var record = checkpoint.RootElement;
                await Assert.That(record[0].GetString()).IsEqualTo("ReactiveDB/Checkpoint4");
                await Assert.That(record[ThirdIndex].GetGuid()).IsEqualTo(committed);
                await Assert.That(record[FourthIndex].GetString()).IsEqualTo(ZoneVersion);
            }

            await using var reopened = await DatabaseFile.OpenAsync(path, new(), token);
            await AssertRowsAsync(reopened.Current);
            await Assert.That(reopened.Current.CommitId).IsEqualTo(committed);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>Builds an older reader payload with its checksum.</summary>
    /// <param name="path">Destination file.</param>
    /// <param name="payload">Explicit legacy JSON.</param>
    /// <returns>Write completion.</returns>
    private static Task WritePayloadAsync(string path, string payload)
    {
        var bytes = System.Text.Encoding.UTF8.GetBytes(payload);
        return File.WriteAllBytesAsync(path, [.. System.Security.Cryptography.SHA256.HashData(bytes), .. bytes]);
    }

    /// <summary>Checks the checkpoint, legacy journal and new journal values.</summary>
    /// <param name="snapshot">Recovered database snapshot.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task AssertRowsAsync(DatabaseSnapshot snapshot)
    {
        var rows = await snapshot.QuerySql("SELECT name FROM items ORDER BY id", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(RowCount);
        await Assert.That(rows[0][NameColumn]).IsEqualTo("checkpoint");
        await Assert.That(rows[1][NameColumn]).IsEqualTo("journal");
        await Assert.That(rows[ThirdIndex][NameColumn]).IsEqualTo("after");
    }
}
