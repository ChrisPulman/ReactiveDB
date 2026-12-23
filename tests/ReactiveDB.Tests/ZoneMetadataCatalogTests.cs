// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography;
using System.Text;
using static ReactiveDB.Tests.SqlCatalogTestHelpers;

namespace ReactiveDB.Tests;

/// <summary>Checks catalog migration from legacy checkpoint and journal metadata.</summary>
public sealed class ZoneMetadataCatalogTests
{
    /// <summary>Commit identity in the legacy checkpoint.</summary>
    private const string FirstId = "00000000-0000-0000-0000-000000000001";

    /// <summary>Commit identity in the legacy journal.</summary>
    private const string SecondId = "00000000-0000-0000-0000-000000000002";

    /// <summary>Legacy catalog checkpoint containing a schema and qualified macro.</summary>
    private const string Checkpoint = $"[\"ReactiveDB/Checkpoint3\",1,\"{FirstId}\",[\"\\u0000schema\",\"s\",\"s\"],[\"\\u0000macro\",\"s⁀increment\",\"CREATE MACRO s.increment(x) AS x + 1\"]]";

    /// <summary>Legacy catalog journal adding another qualified macro.</summary>
    private const string Journal = $"[\"ReactiveDB/WAL2\",2,\"{FirstId}\",\"{SecondId}\",[\"\\u0000macro\",\"s⁀double_value\",\"CREATE MACRO s.double_value(x) AS x * 2\"]]";

    /// <summary>Replays legacy definitions, rewrites a current checkpoint and recovers them again.</summary>
    /// <param name="journal">Whether a WAL2 segment also contributes a macro.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task LegacyCatalog_RewritesAndRetainsDefinitions(bool journal)
    {
        using var root = new TransferRoot();
        var path = root.Combine("catalog.dbrx");
        await WriteAsync(path, Checkpoint);
        if (journal)
        {
            const long journalVersion = 2;
            await WriteAsync(JournalFiles.Destination(path, journalVersion), Journal);
        }

        await Assert.That(await CatalogFormatGateTests.TagAsync(path)).IsEqualTo("ReactiveDB/Checkpoint3");
        var token = CancellationToken.None;
        await using (var recovered = await DatabaseFile.OpenAsync(path, new(), token))
        {
            await VerifyAsync(recovered.Current, journal);
            _ = await recovered.ExecuteSqlAsync("CREATE TABLE s.items (value INTEGER)", token);
            _ = await recovered.ExecuteSqlAsync("INSERT INTO s.items VALUES (s.increment(4))", token);
            await recovered.CheckpointAsync(token);
        }

        await Assert.That(await CatalogFormatGateTests.TagAsync(path)).IsEqualTo("ReactiveDB/Checkpoint4");
        await using var migrated = await DatabaseFile.OpenAsync(path, new(), token);
        await VerifyAsync(migrated.Current, journal);
        await Assert.That(await ReadAsync(migrated.Current, "SELECT value FROM s.items")).IsEqualTo("5");
        _ = await migrated.ExecuteSqlAsync("INSERT INTO s.items VALUES (s.increment(9))", token);
        await Assert.That(await ReadAsync(migrated.Current, "SELECT value FROM s.items ORDER BY value")).IsEqualTo("5,10");
    }

    /// <summary>Checks recovered definitions through the SQL API.</summary>
    /// <param name="snapshot">Recovered catalog.</param>
    /// <param name="journal">Whether the second macro is present.</param>
    /// <returns>Test completion.</returns>
    private static async Task VerifyAsync(DatabaseSnapshot snapshot, bool journal)
    {
        await Assert.That(await ReadAsync(snapshot, "SELECT s.increment(4)")).IsEqualTo("5");
        if (!journal)
        {
            return;
        }

        await Assert.That(await ReadAsync(snapshot, "SELECT s.double_value(4)")).IsEqualTo("8");
    }

    /// <summary>Writes a legacy digest-framed recovery payload.</summary>
    /// <param name="path">Checkpoint or journal segment path.</param>
    /// <param name="json">Legacy payload.</param>
    /// <returns>Test completion.</returns>
    private static async Task WriteAsync(string path, string json)
    {
        var payload = Encoding.UTF8.GetBytes(json);
        await File.WriteAllBytesAsync(path, [.. SHA256.HashData(payload), .. payload]);
    }
}
