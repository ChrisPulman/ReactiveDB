// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;

namespace ReactiveDB.Tests;

/// <summary>Checks concatenated compression frames form one logical CSV byte stream.</summary>
public sealed class TextCompressionFrameTests
{
    /// <summary>Maximum decompressed fixture size.</summary>
    private const int Ceiling = 1024;

    /// <summary>Split after the first UTF-8 byte of the snow character inside a CSV row.</summary>
    private const int Split = 11;

    /// <summary>Expected fixture rows.</summary>
    private const int RowCount = 2;

    /// <summary>Stream queries decode split rows and split UTF-8 sequences across frame boundaries.</summary>
    /// <param name="compression">Compression codec.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(QueryCompression.GZip)]
    [Arguments(QueryCompression.Zstandard)]
    public async Task StreamQueryConcatenatesFrames(QueryCompression compression)
    {
        await using var stream = await FramesAsync(compression);
        const string sql = "SELECT text FROM read_csv_auto('input') ORDER BY id";
        var rows = await stream.QueryCsvAutoAsync(compression, Ceiling, sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(RowCount);
        await Assert.That(rows[0]["text"]).IsEqualTo("雪😀");
        await Assert.That(rows[1]["text"]).IsEqualTo("last");
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Rooted imports decode concatenated frames before parsing CSV records.</summary>
    /// <param name="compression">Compression codec.</param>
    /// <param name="name">SQL compression name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(QueryCompression.GZip, "gzip")]
    [Arguments(QueryCompression.Zstandard, "zstd")]
    public async Task CopyImportConcatenatesFrames(QueryCompression compression, string name)
    {
        using var root = new TransferRoot();
        await using var encoded = await FramesAsync(compression);
        await File.WriteAllBytesAsync(root.Combine("frames.bin"), encoded.ToArray());
        _ = await root.ExecuteAsync("CREATE TABLE records (id INTEGER, text VARCHAR)");
        var copied = await root.ExecuteAsync($"COPY records FROM 'frames.bin' (FORMAT CSV, HEADER true, COMPRESSION '{name}')");
        await Assert.That(copied).IsEqualTo((long)RowCount);
        var rows = await root.Database.Current.QuerySql("SELECT text FROM records ORDER BY id", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows[0]["text"]).IsEqualTo("雪😀");
        await Assert.That(rows[1]["text"]).IsEqualTo("last");
    }

    /// <summary>Independently encodes two frames with a byte boundary inside a multibyte character.</summary>
    /// <param name="compression">Codec.</param>
    /// <returns>Concatenated encoded stream positioned at its start.</returns>
    private static async Task<MemoryStream> FramesAsync(QueryCompression compression)
    {
        var bytes = "id,text\n1,雪😀\n2,last\n"u8.ToArray();
        var output = new MemoryStream();
        foreach (var block in new[] { bytes.AsMemory(0, Split), bytes.AsMemory(Split) })
        {
            await using var frame = new MemoryStream();
            await using (Stream encoder = compression == QueryCompression.GZip
                ? new GZipStream(frame, CompressionMode.Compress, leaveOpen: true)
                : TextCodec.ZstandardEncoder(frame))
            {
                await encoder.WriteAsync(block);
            }

            output.Write(frame.ToArray());
        }

        output.Position = 0;
        return output;
    }
}
