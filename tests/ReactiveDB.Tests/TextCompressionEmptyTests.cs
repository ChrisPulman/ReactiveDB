// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;

namespace ReactiveDB.Tests;

/// <summary>Checks that empty text exports still publish complete compressed containers.</summary>
public sealed class TextCompressionEmptyTests
{
    /// <summary>Gzip magic prefix.</summary>
    private static readonly byte[] GzipMagic = [0x1f, 0x8b];

    /// <summary>Zstandard frame magic prefix.</summary>
    private static readonly byte[] ZstandardMagic = [0x28, 0xb5, 0x2f, 0xfd];

    /// <summary>Empty headerless CSV and line-oriented JSON produce valid empty compressed frames.</summary>
    /// <param name="file">Compressed output filename.</param>
    /// <param name="csv">Whether the payload uses CSV rather than JSON lines.</param>
    /// <param name="gzip">Whether the container uses gzip rather than Zstandard.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("empty.csv.gz", true, true)]
    [Arguments("empty.csv.zst", true, false)]
    [Arguments("empty.json.gz", false, true)]
    [Arguments("empty.json.zst", false, false)]
    public async Task EmptyExportContainsCompleteFrame(string file, bool csv, bool gzip)
    {
        using var root = new TransferRoot();
        _ = await root.ExecuteAsync("CREATE TABLE source (id INTEGER)");
        var options = csv ? "(FORMAT CSV, HEADER false)" : "(FORMAT JSON)";
        await Assert.That(await root.ExecuteAsync($"COPY source TO '{file}' {options}")).IsEqualTo(0L);
        var compressed = await File.ReadAllBytesAsync(root.Combine(file));
        var magic = gzip ? GzipMagic : ZstandardMagic;
        await Assert.That(compressed.Length).IsGreaterThan(magic.Length);
        await Assert.That(compressed.AsSpan(0, magic.Length).SequenceEqual(magic)).IsTrue();
        await using var decoded = new MemoryStream();
        if (gzip)
        {
            await using var input = new MemoryStream(compressed);
            await using var decoder = new GZipStream(input, CompressionMode.Decompress);
            await decoder.CopyToAsync(decoded);
        }
        else
        {
            using var decoder = new ZstdSharp.Decompressor();
            await Assert.That(decoder.Unwrap(compressed).Length).IsEqualTo(0);
        }

        await Assert.That(decoded.Length).IsEqualTo(0L);
        _ = await root.ExecuteAsync("CREATE TABLE restored (id INTEGER)");
        var importOptions = csv ? "(FORMAT CSV, HEADER false)" : "(FORMAT JSON)";
        await Assert.That(await root.ExecuteAsync($"COPY restored FROM '{file}' {importOptions}")).IsEqualTo(0L);
        await Assert.That(await root.Database.Current.QuerySql("SELECT id FROM restored", CancellationToken.None).AnyAsync()).IsFalse();
    }
}
