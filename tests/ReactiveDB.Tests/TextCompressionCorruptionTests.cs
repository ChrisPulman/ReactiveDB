// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks compressed text corruption rejection and COPY transaction rollback.</summary>
public sealed class TextCompressionCorruptionTests
{
    /// <summary>Rejects each truncated footer without publishing decoded rows.</summary>
    /// <param name="suffix">Compression suffix.</param>
    /// <param name="removed">Number of trailing bytes removed.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("gz", 1)]
    [Arguments("gz", 2)]
    [Arguments("gz", 3)]
    [Arguments("gz", 4)]
    [Arguments("gz", 5)]
    [Arguments("gz", 6)]
    [Arguments("gz", 7)]
    [Arguments("gz", 8)]
    [Arguments("gz", 9)]
    [Arguments("zst", 1)]
    [Arguments("zst", 2)]
    [Arguments("zst", 3)]
    [Arguments("zst", 4)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task TruncatedFooterRollsBack(string suffix, int removed) =>
        CheckAsync(suffix, bytes => bytes[..^removed]);

    /// <summary>Rejects checksum corruption and zero-length compressed files.</summary>
    /// <param name="suffix">Compression suffix.</param>
    /// <param name="empty">Whether the compressed file is empty.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("gz", false)]
    [Arguments("gz", true)]
    [Arguments("zst", false)]
    [Arguments("zst", true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ChecksumAndEmptyFileRollBack(string suffix, bool empty) =>
        CheckAsync(suffix, bytes =>
        {
            if (empty)
            {
                return [];
            }

            const int gzipFooterSize = 8;
            const int zstdChecksumSize = 4;
            var offset = suffix == "gz" ? gzipFooterSize : zstdChecksumSize;
            bytes[^offset] ^= 1;
            return bytes;
        });

    /// <summary>Creates an independent valid compressed file and checks failed import atomicity.</summary>
    /// <param name="suffix">Compression suffix.</param>
    /// <param name="damage">Byte mutation.</param>
    /// <returns>Verification completion.</returns>
    private static async Task CheckAsync(string suffix, Func<byte[], byte[]> damage)
    {
        using var root = new TransferRoot();
        _ = await root.ExecuteAsync("CREATE TABLE source (id INTEGER, label VARCHAR)");
        _ = await root.ExecuteAsync("INSERT INTO source VALUES (1,'first'),(2,'second'),(3,'third')");
        var filename = $"payload.csv.{suffix}";
        _ = await root.ExecuteAsync($"COPY source TO '{filename}' (HEADER true)");
        var original = await File.ReadAllBytesAsync(root.Combine(filename), CancellationToken.None);
        await File.WriteAllBytesAsync(root.Combine(filename), damage(original), CancellationToken.None);
        _ = await root.ExecuteAsync("CREATE TABLE target (id INTEGER, label VARCHAR)");
        _ = await root.ExecuteAsync("INSERT INTO target VALUES (99,'sentinel')");
        var version = root.Database.Current.Version;
        await Assert.That(async () => await root.ExecuteAsync($"COPY target FROM '{filename}' (HEADER true)")).Throws<InvalidDataException>();
        await Assert.That(root.Database.Current.Version).IsEqualTo(version);
        var row = await root.Database.Current.QuerySql("SELECT id, label FROM target", CancellationToken.None).SingleAsync();
        const int sentinel = 99;
        await Assert.That(row["id"]).IsEqualTo(sentinel);
        await Assert.That(row["label"]).IsEqualTo("sentinel");
    }
}
