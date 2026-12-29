// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography;
using System.Text.Json;

namespace ReactiveDB.Verification;

/// <summary>Checks that released packages refuse current checkpoint and journal payloads.</summary>
internal static class ReleasedCatalogGate
{
    /// <summary>Alpha.1 and alpha.2, which know only digest-framed files.</summary>
    internal const int DigestReader = 1;

    /// <summary>Alpha.3, which recognizes paged files and validates the recovery framing.</summary>
    internal const int PagedReader = 2;

    /// <summary>Alpha.4 and alpha.5, which name the version of a payload that they refuse.</summary>
    internal const int VersionReader = 3;

    /// <summary>Report of alpha.3, which recognizes the framing but not the payload.</summary>
    internal const string Malformed = $"{Rejected}Malformed recovery payload.";

    /// <summary>Report of alpha.4 and alpha.5 for a checkpoint from this version.</summary>
    internal const string NewerCheckpoint = $"{Rejected}Trying to read a ReactiveDB checkpoint with format version 4, but this version of ReactiveDB can only read checkpoint versions 1 to 3.";

    /// <summary>Report of alpha.4 and alpha.5 for a journal segment from this version.</summary>
    private const string NewerSegment = $"{Rejected}Trying to read a ReactiveDB journal segment with format version 3, but this version of ReactiveDB can only read journal segment versions 1 to 2.";

    /// <summary>Report prefix of a refused open.</summary>
    private const string Rejected = "rejected=System.IO.InvalidDataException:";

    /// <summary>
    /// Adds and removes catalog definitions on a copied released pair. The released reader must refuse every newly written
    /// journal and checkpoint without changing files, including after the definitions are removed.
    /// </summary>
    /// <param name="path">Copied released checkpoint.</param>
    /// <param name="read">Runs the released reader on a checkpoint and returns its report.</param>
    /// <param name="reader">Capability of the released reader.</param>
    /// <returns>Verification completion.</returns>
    internal static async Task VerifyAsync(string path, Func<string, Task<string>> read, int reader)
    {
        await using (var database = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
        {
            _ = await database.ExecuteBatchAsync("CREATE MACRO twice(x) AS x * 2; CREATE SCHEMA s", CancellationToken.None);
        }

        await RequireCurrentPayloadAsync(Path.Combine($"{path}.wal", "00000000000000000004.wal"), true);
        var (checkpointFailure, segmentFailure) = reader switch
        {
            DigestReader => ($"{Rejected}Unsupported ReactiveDB checkpoint format.", $"{Rejected}Unexpected journal format, version or parent commit."),
            PagedReader => (Malformed, Malformed),
            _ => (NewerCheckpoint, NewerSegment),
        };
        await ExpectUnchangedAsync(read, path, segmentFailure, "current journal segment");
        await using (var database = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
        {
            await database.CheckpointAsync(CancellationToken.None);
        }

        await RequireCurrentPayloadAsync(path, false);
        await ExpectUnchangedAsync(read, path, checkpointFailure, "current checkpoint");
        string plain;
        await using (var database = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
        {
            _ = await database.ExecuteBatchAsync("DROP MACRO twice; DROP SCHEMA s", CancellationToken.None);
            await RequireCurrentPayloadAsync(Path.Combine($"{path}.wal", "00000000000000000005.wal"), true);
            await database.CheckpointAsync(CancellationToken.None);
            plain = await DescribeAsync(database.Current);
        }

        await RequireCurrentPayloadAsync(path, false);
        await ExpectUnchangedAsync(read, path, checkpointFailure, "checkpoint after dropping definitions");
        await using var reopened = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
        Require(await DescribeAsync(reopened.Current) == plain, "Current reader lost rows after dropping definitions.");
    }

    /// <summary>Checks the current payload tag, identities and pinned time zone version.</summary>
    /// <param name="path">Digest-framed checkpoint or journal.</param>
    /// <param name="journal">Whether the file is a journal segment.</param>
    /// <returns>Verification completion.</returns>
    private static async Task RequireCurrentPayloadAsync(string path, bool journal)
    {
        var bytes = await File.ReadAllBytesAsync(path);
        using var document = JsonDocument.Parse(bytes.AsMemory(SHA256.HashSizeInBytes));
        var payload = document.RootElement;
        const int parentOrCommit = 2;
        const int journalCommit = 3;
        const int journalZone = 4;
        Require(payload[0].GetString() == (journal ? "ReactiveDB/WAL3" : "ReactiveDB/Checkpoint4"), "Unexpected current payload tag.");
        Require(Guid.TryParse(payload[parentOrCommit].GetString(), out _), "Invalid payload identity.");
        Require(!journal || Guid.TryParse(payload[journalCommit].GetString(), out _), "Invalid journal commit identity.");
        Require(payload[journal ? journalZone : journalCommit].GetString() == "2025b", "Unexpected persisted time zone version.");
    }

    /// <summary>Runs the released reader, requiring its report and byte-identical files.</summary>
    /// <param name="read">Released reader.</param>
    /// <param name="path">Checkpoint path.</param>
    /// <param name="expected">Exact failure report.</param>
    /// <param name="description">File being refused.</param>
    /// <returns>Verification completion.</returns>
    private static async Task ExpectUnchangedAsync(Func<string, Task<string>> read, string path, string expected, string description)
    {
        var before = await FingerprintAsync(path);
        var report = await read(path);
        Require(report == expected, $"Expected refusal for the {description} but the released package reported '{report}'.");
        Require(await FingerprintAsync(path) == before, $"Reading the {description} changed the database files.");
        await Console.Out.WriteLineAsync($"PASS: released package refuses a {description}: {report}");
    }

    /// <summary>Formats the current version and released fixture rows.</summary>
    /// <param name="snapshot">Current database snapshot.</param>
    /// <returns>Version and ordered rows.</returns>
    private static async Task<string> DescribeAsync(DatabaseSnapshot snapshot)
    {
        var rows = new List<string>();
        await foreach (var row in snapshot.QuerySql("SELECT id, name FROM items ORDER BY id", CancellationToken.None))
        {
            rows.Add($"{row["id"]}:{row["name"]}");
        }

        return $"version={snapshot.Version};rows={string.Join(',', rows)}";
    }

    /// <summary>Lists every file of the database with its SHA-256.</summary>
    /// <param name="path">Checkpoint path.</param>
    /// <returns>Ordered names and hashes.</returns>
    private static async Task<string> FingerprintAsync(string path)
    {
        var parts = new List<string>();
        foreach (var file in Directory.GetFiles(Path.GetDirectoryName(path)!, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            parts.Add($"{file}={Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(file)))}");
        }

        return string.Join(';', parts);
    }

    /// <summary>Throws on a failed acceptance condition.</summary>
    /// <param name="condition">Condition that must hold.</param>
    /// <param name="message">Failure description.</param>
    /// <exception cref="InvalidOperationException">The condition is false.</exception>
    private static void Require(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }
}
