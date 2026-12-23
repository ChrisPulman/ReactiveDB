// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;
using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Checks decoded-byte limits independently for each compressed COPY input.</summary>
public sealed class TextCompressionLimitTests
{
    /// <summary>Number of successfully imported files.</summary>
    private const long FileCount = 2;

    /// <summary>Repeated records in the oversized expansion fixture.</summary>
    private const int ExpansionRows = 128;

    /// <summary>Accepts exact per-file limits and rolls back when any decoded file exceeds its allowance.</summary>
    /// <param name="format">COPY input format.</param>
    /// <param name="content">Single-row physical text.</param>
    /// <param name="record">Repeated data record for a larger expansion.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("CSV", "id\n1\n", "1\n")]
    [Arguments("JSON", "{\"id\":1}\n", "{\"id\":1}\n")]
    public async Task PerFileExactLimitsAndAtomicFailure(string format, string content, string record)
    {
        using var root = new TransferRoot();
        await CompressAsync(root.Combine("first.gz"), content);
        await CompressAsync(root.Combine("second.gz"), content);
        var large = new StringBuilder(format == "CSV" ? "id\n" : string.Empty);
        for (var index = 0; index < ExpansionRows; index++)
        {
            _ = large.Append(record);
        }

        await CompressAsync(root.Combine("large.gz"), large.ToString());
        _ = await root.ExecuteAsync("CREATE TABLE t(id INTEGER)");
        var limit = Encoding.UTF8.GetByteCount(content);
        var options = $"FORMAT {format},COMPRESSION GZIP,MAX_DECODED_BYTES {limit}";
        var copied = await root.ExecuteAsync($"COPY t FROM ['first.gz','second.gz'] ({options})");
        await Assert.That(copied).IsEqualTo(FileCount);
        var version = root.Database.Current.Version;
        await Assert.That(async () => await root.ExecuteAsync(
            $"COPY t FROM 'first.gz' (FORMAT {format},COMPRESSION GZIP,MAX_DECODED_BYTES {limit - 1})"))
            .Throws<InvalidDataException>();
        await Assert.That(root.Database.Current.Version).IsEqualTo(version);
        await Assert.That(async () => await root.ExecuteAsync($"COPY t FROM ['first.gz','large.gz'] ({options})"))
            .Throws<InvalidDataException>();
        await Assert.That(root.Database.Current.Version).IsEqualTo(version);
        var count = await root.Database.Current.QuerySql("SELECT COUNT(*) AS n FROM t", CancellationToken.None).SingleAsync();
        await Assert.That(count["n"]).IsEqualTo(FileCount);
    }

    /// <summary>Builds an independent gzip fixture from exact UTF8 bytes.</summary>
    /// <param name="path">Fixture destination.</param>
    /// <param name="content">Uncompressed input.</param>
    /// <returns>Completion of compressed output.</returns>
    private static async Task CompressAsync(string path, string content)
    {
        await using var file = File.Create(path);
        await using var compressor = new GZipStream(file, CompressionLevel.SmallestSize);
        await compressor.WriteAsync(Encoding.UTF8.GetBytes(content));
    }
}
