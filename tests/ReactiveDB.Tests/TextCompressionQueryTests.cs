// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks Zstandard-compressed CSV and JSON query streams.</summary>
public sealed class TextCompressionQueryTests
{
    /// <summary>Maximum individual JSON record size.</summary>
    private const int ObjectLimit = 1024;

    /// <summary>Schema inference sample size.</summary>
    private const int JsonSample = 1;

    /// <summary>Projected name field.</summary>
    private const string NameColumn = "name";

    /// <summary>Two CSV records with a header.</summary>
    private static readonly byte[] CsvBytes = "name,id\nAda,1\nLin,2\n"u8.ToArray();

    /// <summary>Two JSON records in an array.</summary>
    private static readonly byte[] JsonBytes = "[{\"name\":\"Ada\",\"id\":1},{\"name\":\"Lin\",\"id\":2}]"u8.ToArray();

    /// <summary>Accepts an exact decoded byte limit, returning records and leaving the compressed stream open.</summary>
    /// <param name="csv">Whether to query CSV rather than JSON.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task ExactLimitAndOwnership(bool csv)
    {
        var bytes = csv ? CsvBytes : JsonBytes;
        await using var input = Compress(bytes);
        var rows = await Query(input, csv, bytes.Length).ToArrayAsync();
        const int count = 2;
        await Assert.That(rows.Length).IsEqualTo(count);
        await Assert.That(rows[0][NameColumn]).IsEqualTo("Ada");
        await Assert.That(rows[1][NameColumn]).IsEqualTo("Lin");
        await Assert.That(input.CanRead).IsTrue();
    }

    /// <summary>Disposes an unfinished query while keeping the caller-owned stream open.</summary>
    /// <param name="csv">Whether to query CSV rather than JSON.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task EarlyExitLeavesStreamOpen(bool csv)
    {
        var bytes = csv ? CsvBytes : JsonBytes;
        await using var input = Compress(bytes);
        await using (var cursor = Query(input, csv, bytes.Length).GetAsyncEnumerator())
        {
            await Assert.That(await cursor.MoveNextAsync()).IsTrue();
            await Assert.That(cursor.Current[NameColumn]).IsEqualTo("Ada");
        }

        await Assert.That(input.CanRead).IsTrue();
        input.Position = 0;
        await Assert.That(input.ReadByte() >= 0).IsTrue();
    }

    /// <summary>Rejects a decoded byte count one over the limit without closing the source.</summary>
    /// <param name="csv">Whether to query CSV rather than JSON.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task ExceedingLimitLeavesStreamOpen(bool csv)
    {
        var bytes = csv ? CsvBytes : JsonBytes;
        await using var input = Compress(bytes);
        await Assert.That(async () => await Query(input, csv, bytes.Length - 1).ToArrayAsync()).Throws<InvalidDataException>();
        await Assert.That(input.CanRead).IsTrue();
    }

    /// <summary>Queries the selected decoded text format.</summary>
    /// <param name="input">Caller-owned compressed stream.</param>
    /// <param name="csv">Whether to query CSV.</param>
    /// <param name="limit">Maximum decoded byte count.</param>
    /// <returns>Projected rows.</returns>
    private static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Query(Stream input, bool csv, int limit) => csv
        ? input.QueryCsvAutoAsync(QueryCompression.Zstandard, limit, "SELECT name FROM read_csv_auto('input')", CancellationToken.None)
        : input.QueryJsonAutoAsync(QueryCompression.Zstandard, limit, JsonSample, ObjectLimit, "SELECT name FROM read_json_auto('input')", CancellationToken.None);

    /// <summary>Builds an independent Zstandard frame positioned at its beginning.</summary>
    /// <param name="bytes">Uncompressed UTF-8 source.</param>
    /// <returns>Compressed input stream.</returns>
    private static MemoryStream Compress(byte[] bytes)
    {
        using var compressor = new ZstdSharp.Compressor();
        return new(compressor.Wrap(bytes).ToArray());
    }
}
