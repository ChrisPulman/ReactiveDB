// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;
using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Checks compressed JSON COPY using implicit filename suffixes.</summary>
public sealed class TextCompressionJsonTests
{
    /// <summary>Expected exported and imported row count.</summary>
    private const long RowCount = 2;

    /// <summary>Expected JSON Lines after independent decompression.</summary>
    private const string Lines = "{\"id\":1,\"name\":\"alpha\"}\n{\"id\":2,\"name\":null}\n";

    /// <summary>Expected JSON array after independent decompression.</summary>
    private const string Array = "[{\"id\":1,\"name\":\"alpha\"},{\"id\":2,\"name\":null}]";

    /// <summary>Exports and imports compressed JSON Lines and arrays for each supported suffix.</summary>
    /// <param name="file">Compressed JSON filename.</param>
    /// <param name="gzip">Whether the compression is gzip.</param>
    /// <param name="array">Whether to export a JSON array.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("records.json.gz", true, false)]
    [Arguments("records.jsonl.zst", false, false)]
    [Arguments("records.ndjson.zstd", false, false)]
    [Arguments("records.json.gz", true, true)]
    [Arguments("records.jsonl.zst", false, true)]
    [Arguments("records.ndjson.zstd", false, true)]
    public async Task JsonCopyRoundTrips(string file, bool gzip, bool array)
    {
        using var root = new TransferRoot();
        _ = await root.ExecuteAsync("CREATE TABLE src (id INTEGER, name VARCHAR)");
        _ = await root.ExecuteAsync("INSERT INTO src VALUES (1,'alpha'),(2,NULL)");
        var options = array ? "(ARRAY true)" : string.Empty;
        await Assert.That(await root.ExecuteAsync($"COPY (SELECT * FROM src ORDER BY id) TO '{file}' {options}")).IsEqualTo(RowCount);

        await using (var input = File.OpenRead(root.Combine(file)))
        {
            await using Stream decoder = gzip
                ? new GZipStream(input, CompressionMode.Decompress)
                : new ZstdSharp.DecompressionStream(input);
            using var reader = new StreamReader(decoder, Encoding.UTF8);
            await Assert.That(await reader.ReadToEndAsync()).IsEqualTo(array ? Array : Lines);
        }

        _ = await root.ExecuteAsync("CREATE TABLE dst (id INTEGER, name VARCHAR)");
        await Assert.That(await root.ExecuteAsync($"COPY dst FROM '{file}'")).IsEqualTo(RowCount);
        var rows = await TransferRoot.RowsAsync(root.Database.Current, "SELECT * FROM dst ORDER BY id");
        await Assert.That(rows).IsEquivalentTo(["id=Int32:1;name=String:alpha;", "id=Int32:2;name=null;"]);
    }
}
