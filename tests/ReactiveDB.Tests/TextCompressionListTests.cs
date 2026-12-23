// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;

namespace ReactiveDB.Tests;

/// <summary>Checks mixed compressed and uncompressed CSV COPY sources.</summary>
public sealed class TextCompressionListTests
{
    /// <summary>Table used for list and glob imports.</summary>
    private const string CreateTable = "CREATE TABLE t (id INTEGER)";

    /// <summary>Query preserving the input order of inserted records.</summary>
    private const string ReadRows = "SELECT id FROM t";

    /// <summary>Expands globs in order, reads repeated paths and skips each file's own header.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MixedListAndGlob_ReadEachCodecInOrder()
    {
        using var root = new TransferRoot();
        await WriteFilesAsync(root);
        _ = await root.ExecuteAsync(CreateTable);
        const long expected = 5;
        const string sql = "COPY t FROM ['part3.csv.zst', 'part*.csv*', 'part2.csv.gz'] (HEADER true)";
        await Assert.That(await root.ExecuteAsync(sql)).IsEqualTo(expected);
        var rows = await TransferRoot.RowsAsync(root.Database.Current, ReadRows);
        await Assert.That(string.Join('|', rows)).IsEqualTo("id=Int32:3;|id=Int32:1;|id=Int32:2;|id=Int32:3;|id=Int32:2;");
    }

    /// <summary>A corrupt late compressed file rolls back every earlier file in the statement.</summary>
    /// <param name="suffix">Compressed file suffix.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("gz")]
    [Arguments("zst")]
    public async Task CorruptLateFile_RollsBackAllRows(string suffix)
    {
        using var root = new TransferRoot();
        await WriteFilesAsync(root);
        await File.WriteAllTextAsync(root.Combine($"bad.csv.{suffix}"), "not a compressed frame");
        _ = await root.ExecuteAsync(CreateTable);
        _ = await root.ExecuteAsync("INSERT INTO t VALUES (9)");
        var version = root.Database.Current.Version;
        var sql = $"COPY t FROM ['part1.csv', 'part3.csv.zst', 'bad.csv.{suffix}'] (HEADER true)";
        await Assert.That(async () => await root.ExecuteAsync(sql)).Throws<Exception>();
        await Assert.That(root.Database.Current.Version).IsEqualTo(version);
        var rows = await TransferRoot.RowsAsync(root.Database.Current, ReadRows);
        await Assert.That(string.Join('|', rows)).IsEqualTo("id=Int32:9;");
    }

    /// <summary>Writes independently encoded files with individual headers.</summary>
    /// <param name="root">Granted transfer root.</param>
    /// <returns>Test completion.</returns>
    private static async Task WriteFilesAsync(TransferRoot root)
    {
        await File.WriteAllTextAsync(root.Combine("part1.csv"), "id\n1\n");
        await using (var file = File.Create(root.Combine("part2.csv.gz")))
        await using (var gzip = new GZipStream(file, CompressionMode.Compress))
        {
            await gzip.WriteAsync("id\n2\n"u8.ToArray());
        }

        using var zstd = new ZstdSharp.Compressor();
        var frame = zstd.Wrap("id\n3\n"u8).ToArray();
        await File.WriteAllBytesAsync(root.Combine("part3.csv.zst"), frame);
    }
}
