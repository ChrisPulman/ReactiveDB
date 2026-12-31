// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography;
using System.Text.Json;
using static ReactiveDB.Tests.SqlCatalogTestHelpers;

namespace ReactiveDB.Tests;

/// <summary>Checks current recovery framing and legacy catalog format gates.</summary>
public sealed class CatalogFormatGateTests
{
    /// <summary>Commit identity used by hand-built payloads.</summary>
    private const string Identity = "00000000-0000-0000-0000-000000000001";

    /// <summary>Parent identity used by hand-built journal payloads.</summary>
    private const string Parent = "00000000-0000-0000-0000-000000000002";

    /// <summary>A reserved schema entry.</summary>
    private const string SchemaEntry = "[\"\\u0000schema\",\"s\",\"s\"]";

    /// <summary>Checkpoint format for new writes.</summary>
    private const string CurrentCheckpoint = "ReactiveDB/Checkpoint7";

    /// <summary>Journal format for new writes.</summary>
    private const string CurrentJournal = "ReactiveDB/WAL6";

    /// <summary>Pinned timezone database release in new headers.</summary>
    private const string ZoneVersion = "2025b";

    /// <summary>Tables, rows and temporary objects use the current checkpoint and journal versions.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task PlainCatalogUsesCurrentVersions() => WithPathAsync(static async path =>
    {
        var token = CancellationToken.None;
        await using (var database = await DatabaseFile.OpenAsync(path, new(), token))
        {
            _ = await database.ExecuteSqlAsync("CREATE TABLE t (i INTEGER)", token);
            const string setup = "INSERT INTO t VALUES (1); "
                + "CREATE TEMP TABLE x (i INTEGER); CREATE TEMP VIEW v AS SELECT i FROM x; INSERT INTO x VALUES (2); SET search_path = 'main'";
            _ = await database.ExecuteBatchAsync(setup, token);
            await Assert.That(await TagAsync(path)).IsEqualTo(CurrentCheckpoint);
            await AssertZoneAsync(path, false);
            await Assert.That(await SegmentsAsync(path)).StartsWith(CurrentJournal);
            await database.CheckpointAsync(token);
            _ = await database.ExecuteBatchAsync("INSERT INTO temp.x VALUES (3); INSERT INTO t VALUES (4)", token);
            await Assert.That(await SegmentsAsync(path)).StartsWith(CurrentJournal);
            await database.CheckpointAsync(token);
        }

        await Assert.That(await TagAsync(path)).IsEqualTo(CurrentCheckpoint);
        await AssertZoneAsync(path, false);
        await using var reopened = await DatabaseFile.OpenAsync(path, new(), token);
        await Assert.That(await ReadAsync(reopened.Current, "SELECT count(*) FROM t")).IsEqualTo("2");
    });

    /// <summary>A schema or macro remains readable through the current format after creation and removal.</summary>
    /// <param name="create">Statement that adds the definition.</param>
    /// <param name="drop">Statement that removes it.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("CREATE SCHEMA s", "DROP SCHEMA s")]
    [Arguments("CREATE MACRO m(x) AS x", "DROP MACRO m")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task DefinitionsUseCurrentVersions(string create, string drop) => WithPathAsync(async path =>
    {
        var token = CancellationToken.None;
        await using (var database = await DatabaseFile.OpenAsync(path, new(), token))
        {
            _ = await database.ExecuteSqlAsync("CREATE TABLE t (i INTEGER)", token);
            await Assert.That(await TagAsync(path)).IsEqualTo(CurrentCheckpoint);
            _ = await database.ExecuteSqlAsync(create, token);
            _ = await database.ExecuteSqlAsync("INSERT INTO t VALUES (1)", token);
            await Assert.That(await SegmentsAsync(path)).IsEqualTo("ReactiveDB/WAL6,ReactiveDB/WAL6");
            await database.CheckpointAsync(token);
        }

        await Assert.That(await TagAsync(path)).IsEqualTo(CurrentCheckpoint);
        await AssertZoneAsync(path, false);
        await using (var reopened = await DatabaseFile.OpenAsync(path, new(), token))
        {
            await Assert.That(reopened.Current.Definitions.IsEmpty).IsFalse();
            _ = await reopened.ExecuteSqlAsync(drop, token);
            _ = await reopened.ExecuteSqlAsync("INSERT INTO t VALUES (2)", token);
            await Assert.That(await SegmentsAsync(path)).IsEqualTo("ReactiveDB/WAL6,ReactiveDB/WAL6");
            await reopened.CheckpointAsync(token);
        }

        await Assert.That(await TagAsync(path)).IsEqualTo(CurrentCheckpoint);
        await AssertZoneAsync(path, false);
        await using var dropped = await DatabaseFile.OpenAsync(path, new(), token);
        await Assert.That(dropped.Current.Definitions.IsEmpty).IsTrue();
        await Assert.That(await ReadAsync(dropped.Current, "SELECT count(*) FROM t")).IsEqualTo("2");
    });

    /// <summary>Paged and generation-3 containers hold the gated payload and reopen it.</summary>
    /// <param name="format3">Whether to publish generation 3 instead of <c>RDBPAGE1</c>.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ContainersHoldGatedCatalogs(bool format3) => WithPathAsync(async path =>
    {
        var token = CancellationToken.None;
        await using (var database = await DatabaseFile.OpenAsync(path, new(), token))
        {
            _ = await database.ExecuteBatchAsync("CREATE SCHEMA s; CREATE TABLE s.t (i INTEGER); INSERT INTO s.t VALUES (7)", token);
            if (format3)
            {
                await database.CheckpointFormat3Async(token);
            }
            else
            {
                await database.CheckpointPagedAsync(token);
            }
        }

        await using var reopened = await DatabaseFile.OpenAsync(path, new(), token);
        await Assert.That(await ReadAsync(reopened.Current, "SELECT i FROM s.t")).IsEqualTo("7");
    });

    /// <summary>Payloads from a newer version name their version and the supported range.</summary>
    /// <param name="json">Future payload.</param>
    /// <param name="journal">Whether the payload is a journal segment.</param>
    /// <param name="message">Expected failure.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(
        $"[\"ReactiveDB/Checkpoint12\",1,\"{Identity}\"]",
        false,
        "Trying to read a ReactiveDB checkpoint with format version 12, but this version of ReactiveDB can only read checkpoint versions 1 to 11.")]
    [Arguments(
        $"[\"ReactiveDB/WAL11\",1,\"{Parent}\",\"{Identity}\"]",
        true,
        "Trying to read a ReactiveDB journal segment with format version 11, but this version of ReactiveDB can only read journal segment versions 1 to 10.")]
    [Arguments("[\"ReactiveDB/Checkpoint1\",1]", false, "Malformed recovery payload.")]
    [Arguments("[\"ReactiveDB/Checkpoint-4\",1]", false, "Malformed recovery payload.")]
    [Arguments("[\"ReactiveDB/WAL\",1]", true, "Malformed recovery payload.")]
    [Arguments("[\"ReactiveDB/Checkpoint4\",1]", true, "Malformed recovery payload.")]
    public async Task UnsupportedVersionsAreNamed(string json, bool journal, string message)
    {
        using var document = JsonDocument.Parse(json);
        var error = await Assert.That(() => RecoveryFraming.Validate(document.RootElement, journal, CancellationToken.None)).Throws<InvalidDataException>();
        await Assert.That(error!.Message).IsEqualTo(message);
    }

    /// <summary>Opening a file from a newer version reports the version through the public API.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task FutureCheckpointIsNamedOnOpen() => WithPathAsync(static async path =>
    {
        var payload = "[\"ReactiveDB/Checkpoint12\",1,\"00000000-0000-0000-0000-000000000001\"]"u8.ToArray();
        await File.WriteAllBytesAsync(path, [.. SHA256.HashData(payload), .. payload]);
        var error = await Assert.That(async () => { await using var database = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None); }).Throws<InvalidDataException>();
        await Assert.That(error!.Message).Contains("format version 12").And.Contains("versions 1 to 11");
    });

    /// <summary>Schema and macro entries are valid only in the gated payload versions.</summary>
    /// <param name="json">Payload.</param>
    /// <param name="journal">Whether the payload is a journal segment.</param>
    /// <param name="valid">Whether framing accepts it.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments($"[\"ReactiveDB/Checkpoint3\",1,\"{Identity}\",{SchemaEntry}]", false, true)]
    [Arguments($"[\"ReactiveDB/WAL2\",1,\"{Parent}\",\"{Identity}\",{SchemaEntry}]", true, true)]
    [Arguments($"[\"ReactiveDB/Checkpoint4\",1,\"{Identity}\",\"2025b\",{SchemaEntry}]", false, true)]
    [Arguments($"[\"ReactiveDB/WAL3\",1,\"{Parent}\",\"{Identity}\",\"2025b\",{SchemaEntry}]", true, true)]
    [Arguments($"[\"ReactiveDB/Checkpoint2\",1,\"{Identity}\",{SchemaEntry}]", false, false)]
    [Arguments($"[\"ReactiveDB/1\",1,{SchemaEntry}]", false, false)]
    [Arguments($"[\"ReactiveDB/WAL1\",1,\"{Parent}\",\"{Identity}\",{SchemaEntry}]", true, false)]
    public async Task DefinitionsNeedGatedVersions(string json, bool journal, bool valid)
    {
        using var document = JsonDocument.Parse(json);
        if (valid)
        {
            _ = RecoveryFraming.Validate(document.RootElement, journal, CancellationToken.None);
            await Assert.That(valid).IsTrue();
        }
        else
        {
            _ = await Assert.That(() => RecoveryFraming.Validate(document.RootElement, journal, CancellationToken.None)).Throws<InvalidDataException>();
        }
    }

    /// <summary>Reads the format tag of a digest-framed checkpoint or segment.</summary>
    /// <param name="file">File path.</param>
    /// <returns>Format tag.</returns>
    internal static async Task<string> TagAsync(string file)
    {
        using var document = await JournalFiles.ReadAsync(file, CancellationToken.None);
        return document.RootElement[0].GetString()!;
    }

    /// <summary>Lists the format tags of the journal segments in commit order.</summary>
    /// <param name="path">Database path.</param>
    /// <returns>Comma-separated tags.</returns>
    private static async Task<string> SegmentsAsync(string path)
    {
        var tags = new List<string>();
        foreach (var file in Directory.GetFiles($"{path}.wal", "*.wal").Order(StringComparer.Ordinal))
        {
            await AssertZoneAsync(file, true);
            tags.Add(await TagAsync(file));
        }

        return string.Join(',', tags);
    }

    /// <summary>Checks the pinned release immediately after the commit identities.</summary>
    /// <param name="file">Framed recovery file.</param>
    /// <param name="journal">Whether the file is a journal segment.</param>
    /// <returns>Verification completion.</returns>
    private static async Task AssertZoneAsync(string file, bool journal)
    {
        const int checkpointVersionIndex = 3;
        const int journalVersionIndex = 4;
        using var document = await JournalFiles.ReadAsync(file, CancellationToken.None);
        await Assert.That(document.RootElement[journal ? journalVersionIndex : checkpointVersionIndex].GetString()).IsEqualTo(ZoneVersion);
    }
}
