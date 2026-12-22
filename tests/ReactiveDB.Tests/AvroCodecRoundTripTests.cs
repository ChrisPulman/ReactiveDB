// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Checks codec container round trips over full and partial blocks.</summary>
public sealed class AvroCodecRoundTripTests
{
    /// <summary>Number of rows spanning two full blocks and a tail.</summary>
    private const int RowCount = 5;

    /// <summary>Maximum records per block.</summary>
    private const int BlockRecords = 2;

    /// <summary>Scale factor for a positive Avro zigzag-encoded length.</summary>
    private const int ZigzagFactor = 2;

    /// <summary>Interval between records with null notes.</summary>
    private const int NullNoteInterval = 2;

    /// <summary>Nested, nullable, collection, and binary fixture schema.</summary>
    private const string Schema = """
        {"type":"record","name":"CodecRow","fields":[
          {"name":"id","type":"int"},
          {"name":"note","type":["null","string"]},
          {"name":"items","type":{"type":"array","items":"int"}},
          {"name":"attributes","type":{"type":"map","values":"long"}},
          {"name":"child","type":{"type":"record","name":"Child","fields":[{"name":"data","type":"bytes"}]}}]}
        """;

    /// <summary>Round trips nested values and writes the codec's exact metadata name.</summary>
    /// <param name="codec">Block compression codec.</param>
    /// <param name="codecName">Expected Avro metadata spelling.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(AvroCodec.None, "null")]
    [Arguments(AvroCodec.Deflate, "deflate")]
    [Arguments(AvroCodec.Snappy, "snappy")]
    [Arguments(AvroCodec.Zstandard, "zstandard")]
    public async Task Codec_RoundTripsMultipleBlocks(AvroCodec codec, string codecName)
    {
        var input = new IReadOnlyDictionary<string, object?>[RowCount];
        for (var index = 0; index < input.Length; index++)
        {
            input[index] = new Dictionary<string, object?>
            {
                ["id"] = index,
                ["note"] = index % NullNoteInterval == 0 ? null : $"row-{index}",
                ["items"] = new object?[] { index, -index },
                ["attributes"] = new Dictionary<string, object?> { ["count"] = (long)index },
                ["child"] = new Dictionary<string, object?> { ["data"] = new[] { (byte)index } },
            };
        }

        await using var stream = new MemoryStream();
        await AvroFile.WriteAsync(stream, Schema, input.ToAsyncEnumerable(), codec, BlockRecords, CancellationToken.None);
        await Assert.That(stream.CanWrite).IsTrue();

        var metadata = Encoding.UTF8.GetBytes($"avro.codec{(char)(codecName.Length * ZigzagFactor)}{codecName}");
        await Assert.That(stream.ToArray().AsSpan().IndexOf(metadata) >= 0).IsTrue();
        stream.Position = 0;
        var rows = await AvroFile.ReadAsync(stream, CancellationToken.None).ToArrayAsync();
        await Assert.That(stream.CanRead).IsTrue();
        await Assert.That(rows.Length).IsEqualTo(RowCount);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index]["id"]).IsEqualTo(index);
            await Assert.That(rows[index]["note"]).IsEqualTo(index % NullNoteInterval == 0 ? null : $"row-{index}");
            var items = (object?[])rows[index]["items"]!;
            await Assert.That(items.Length).IsEqualTo(BlockRecords);
            await Assert.That(items[0]).IsEqualTo(index);
            await Assert.That(items[1]).IsEqualTo(-index);
            var attributes = (IReadOnlyDictionary<string, object?>)rows[index]["attributes"]!;
            await Assert.That(attributes["count"]).IsEqualTo((long)index);
            var child = (IReadOnlyDictionary<string, object?>)rows[index]["child"]!;
            await Assert.That((byte[])child["data"]!).IsEquivalentTo(new[] { (byte)index });
        }
    }
}
