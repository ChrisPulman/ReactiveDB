// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks cumulative limits across a plain column and a compressed dictionary column.</summary>
public sealed class ParquetDictionaryLimitTests
{
    /// <summary>Number of rows alternating between two sensor names.</summary>
    private const int Rows = 4;

    /// <summary>Distinct labels in the dictionary.</summary>
    private const int SensorCount = 2;

    /// <summary>Two physical columns and two distinct dictionary entries.</summary>
    private const int Values = Rows + Rows + SensorCount;

    /// <summary>Checks exact limits and a one-unit deficit in each dimension independently.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CountsDictionaryAndExpandedPages()
    {
        const string sensor = "sensor";
        const string reading = "reading";
        const int nameLength = 512;
        var first = new string('a', nameLength);
        var second = new string('b', nameLength);
        var schema = new Dictionary<string, Type> { [reading] = typeof(int), [sensor] = typeof(string) };
        var input = new IReadOnlyDictionary<string, object?>[Rows];
        for (var index = 0; index < Rows; index++)
        {
            input[index] = new Dictionary<string, object?> { [reading] = index, [sensor] = index % SensorCount == 0 ? first : second };
        }

        await using var stream = new MemoryStream();
        _ = await Parquet.WriteAsync(input.ToAsyncEnumerable(), schema, stream, ParquetCompression.Gzip, true, true, CancellationToken.None);
        var bytes = ExpandedSize(stream.ToArray());
        await Assert.That((long)bytes).IsGreaterThan(stream.Length);
        stream.Position = 0;
        var exact = new ParquetReadLimits(stream.Length, Rows, Values, bytes);
        var output = await Parquet.ReadAsync(stream, exact, CancellationToken.None).ToArrayAsync();
        await Assert.That(output.Length).IsEqualTo(Rows);
        await Assert.That(output[0][sensor]).IsEqualTo(first);
        await Assert.That(output[^1][sensor]).IsEqualTo(second);
        await Assert.That(output[^1][reading]).IsEqualTo(Rows - 1);
        await RejectAsync(stream, Values - 1, bytes);
        await RejectAsync(stream, Values, bytes - 1);
    }

    /// <summary>Sums the declared raw payload sizes of the numeric, dictionary and index pages without their headers.</summary>
    /// <param name="file">Encoded file.</param>
    /// <returns>Total expanded page bytes.</returns>
    private static int ExpandedSize(byte[] file)
    {
        const int magicBytes = 4;
        const int rawSize = 2;
        const int storedSize = 3;
        const int pages = 3;
        var offset = magicBytes;
        var bytes = 0;
        for (var index = 0; index < pages; index++)
        {
            var header = ParquetCompact.Read(file, ref offset);
            bytes += (int)header[rawSize];
            offset += (int)header[storedSize];
        }

        return bytes;
    }

    /// <summary>Checks that no row escapes from the over-budget group.</summary>
    /// <param name="stream">Compressed file.</param>
    /// <param name="values">Physical value allowance.</param>
    /// <param name="bytes">Expanded byte allowance.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task RejectAsync(MemoryStream stream, int values, int bytes)
    {
        stream.Position = 0;
        var limits = new ParquetReadLimits(stream.Length, Rows, values, bytes);
        await using var cursor = Parquet.ReadAsync(stream, limits, CancellationToken.None).GetAsyncEnumerator();
        await Assert.That(async () => await cursor.MoveNextAsync()).Throws<InvalidDataException>();
    }
}
