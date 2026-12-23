// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography;

namespace ReactiveDB.Tests;

/// <summary>Checks checkpoint timezone release compatibility before recovery mutates files.</summary>
public sealed class ZoneMetadataCheckpointTests
{
    /// <summary>Gets a checksum-valid checkpoint with an unsupported timezone release after its commit identity.</summary>
    private static ReadOnlySpan<byte> MismatchedCheckpoint => "[\"ReactiveDB/Checkpoint4\",1,\"00000000-0000-0000-0000-000000000001\",\"2025a\"]"u8;

    /// <summary>Rejects mismatched timezone metadata despite a valid envelope checksum without changing recovery files.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MismatchedZoneReleaseLeavesFilesUnchanged()
    {
        using var root = new TransferRoot();
        var path = root.Combine("zones.dbrx");
        await using (var database = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
        {
            _ = await database.ExecuteSqlAsync("CREATE TABLE retained(id INTEGER)", CancellationToken.None);
            _ = await database.ExecuteSqlAsync("INSERT INTO retained VALUES (1)", CancellationToken.None);
            await database.CheckpointAsync(CancellationToken.None);
        }

        var original = await File.ReadAllBytesAsync(path);
        var payload = MismatchedCheckpoint.ToArray();
        byte[] envelope = [.. SHA256.HashData(payload), .. payload];
        await File.WriteAllBytesAsync(path, envelope);
        var files = Directory.GetFiles(root.Path, "*", SearchOption.AllDirectories);
        var saved = new Dictionary<string, byte[]>();
        foreach (var file in files)
        {
            saved.Add(file, await File.ReadAllBytesAsync(file));
        }

        await Assert.That(async () =>
        {
            await using var rejected = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
        }).Throws<InvalidDataException>();
        await Assert.That(Directory.GetFiles(root.Path, "*", SearchOption.AllDirectories)).IsEquivalentTo(files);
        foreach (var file in files)
        {
            var actual = await File.ReadAllBytesAsync(file);
            await Assert.That(actual.AsSpan().SequenceEqual(saved[file])).IsTrue();
        }

        await File.WriteAllBytesAsync(path, original);
        await using var recovered = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
        var row = await recovered.Current.QuerySql("SELECT id FROM retained", CancellationToken.None).SingleAsync();
        await Assert.That(row["id"]).IsEqualTo(1);
    }
}
