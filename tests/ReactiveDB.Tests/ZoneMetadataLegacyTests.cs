// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography;
using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Checks zone metadata upgrades of pre-zone recovery payloads.</summary>
public sealed class ZoneMetadataLegacyTests
{
    /// <summary>Legacy journal fixture at version three.</summary>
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
    /// <param name="catalog">Include the schema and macro supported by Checkpoint3 and WAL2.</param>
    /// <param name="paged">Wrap the checkpoint in pages.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MatrixDataSource]
    public async Task LegacyCheckpointAndJournalUpgrade([Matrix(false, true)] bool catalog, [Matrix(false, true)] bool paged)
    {
        var directory = Directory.CreateTempSubdirectory();
        var path = Path.Combine(directory.FullName, "upgrade.dbrx");
        var token = CancellationToken.None;
        try
        {
            var journal = Directory.CreateDirectory($"{path}.wal");
            var commitId = await WriteLegacyAsync(path, journal.FullName, catalog, paged, token);
            Guid parent;
            Guid committed;
            await using (var database = await DatabaseFile.OpenAsync(path, new(), token))
            {
                var initial = await database.Current.QuerySql("SELECT name FROM items ORDER BY id", token).ToArrayAsync();
                await Assert.That(initial.Length).IsEqualTo(ThirdIndex);
                await Assert.That(initial[0][NameColumn]).IsEqualTo("checkpoint");
                await Assert.That(initial[1][NameColumn]).IsEqualTo("journal");
                parent = database.Current.CommitId;
                await Assert.That(parent).IsEqualTo(commitId);
                if (catalog)
                {
                    var row = await database.Current.QuerySql("SELECT twice(1) AS n", token).SingleAsync();
                    await Assert.That(row["n"]).IsEqualTo(ThirdIndex);
                    await Assert.That(async () => await database.ExecuteSqlAsync("CREATE SCHEMA s", token)).Throws<InvalidOperationException>().WithMessage("Schema 's' already exists.");
                }

                _ = await database.ExecuteSqlAsync("INSERT INTO items VALUES (3,'after')", token);
                committed = database.Current.CommitId;
                using var segment = await JournalFiles.ReadAsync(Path.Combine(journal.FullName, NewSegment), token);
                var record = segment.RootElement;
                await Assert.That(record[0].GetString()).IsEqualTo("ReactiveDB/WAL3");
                await Assert.That(record[ThirdIndex].GetGuid()).IsEqualTo(parent);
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

    /// <summary>Builds a pre-zone checkpoint and a contiguous journal independently of the current writer.</summary>
    /// <param name="path">Checkpoint path.</param>
    /// <param name="journal">Journal directory.</param>
    /// <param name="catalog">Include the schema and macro.</param>
    /// <param name="paged">Use page framing.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>Commit identity after replay.</returns>
    private static async Task<Guid> WriteLegacyAsync(string path, string journal, bool catalog, bool paged, CancellationToken token)
    {
        const string parentId = "aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee";
        const string commitId = "11111111-2222-3333-4444-555555555555";
        var schema = catalog ? """,["\u0000schema","s","s"]""" : string.Empty;
        var macro = catalog ? """,["\u0000macro","twice","CREATE MACRO twice(x) AS x * 2"]""" : string.Empty;
        var checkpointTag = catalog ? "ReactiveDB/Checkpoint3" : "ReactiveDB/Checkpoint2";
        var segmentTag = catalog ? "ReactiveDB/WAL2" : "ReactiveDB/WAL1";
        var payload = Encoding.UTF8.GetBytes(
            $"""["{checkpointTag}",2,"{parentId}"{schema},["items","id INTEGER PRIMARY KEY, name TEXT",1,[["1","checkpoint"]]]]""");
        if (paged)
        {
            await CheckpointPages.WriteAsync(path, payload, token);
        }
        else
        {
            await File.WriteAllBytesAsync(path, [.. SHA256.HashData(payload), .. payload], token);
        }

        var legacyPath = Path.Combine(journal, LegacySegment);
        var wal = Encoding.UTF8.GetBytes(
            $"""["{segmentTag}",3,"{parentId}","{commitId}"{macro},["items",null,2,[["2","journal"]],[]]]""");
        await File.WriteAllBytesAsync(legacyPath, [.. SHA256.HashData(wal), .. wal], token);
        return Guid.Parse(commitId);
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
