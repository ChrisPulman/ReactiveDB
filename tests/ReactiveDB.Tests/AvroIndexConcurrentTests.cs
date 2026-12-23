// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks shared immutable Avro indexes across independent streams and zero-byte records.</summary>
public sealed class AvroIndexConcurrentTests
{
    /// <summary>Number of records in each overlapping range.</summary>
    private const int RangeCount = 3;

    /// <summary>Start of the second overlapping range.</summary>
    private const int SecondStart = 2;

    /// <summary>Fixture identifier field.</summary>
    private const string IdColumn = "id";

    /// <summary>Null-record schema with zero-byte physical records.</summary>
    private const string NullSchema = """{"type":"record","name":"Empty","fields":[{"name":"value","type":"null"}]}""";

    /// <summary>One immutable index can serve concurrent separate streams and later repeated enumeration.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task SharedIndexSupportsSeparateConcurrentStreams()
    {
        await using var original = await AvroIndexFixture.OpenAsync();
        var index = await AvroFile.ReadIndexAsync(original, CancellationToken.None);
        var bytes = original.ToArray();
        await using var firstStream = new MemoryStream(bytes);
        await using var secondStream = new MemoryStream(bytes);
        var first = AvroFile.ReadRangeAsync(firstStream, index, 0, RangeCount);
        var second = AvroFile.ReadRangeAsync(secondStream, index, SecondStart, RangeCount);
        var firstTask = Task.Run(async () => await first.ToArrayAsync());
        var secondTask = Task.Run(async () => await second.ToArrayAsync());
        var results = await Task.WhenAll(firstTask, secondTask);
        var replay = await first.ToArrayAsync();
        for (var position = 0; position < RangeCount; position++)
        {
            await Assert.That(results[0][position][IdColumn]).IsEqualTo(position);
            await Assert.That(results[1][position][IdColumn]).IsEqualTo(position + SecondStart);
            await Assert.That(replay[position][IdColumn]).IsEqualTo(position);
        }

        await Assert.That(firstStream.CanRead).IsTrue();
        await Assert.That(secondStream.CanRead).IsTrue();
        await Assert.That(original.CanRead).IsTrue();
    }

    /// <summary>Zero payload length does not erase block counts or indexed null records.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task NullFieldBlocksHaveValidZeroBytePayloads()
    {
        await using var stream = new MemoryStream();
        await AvroFile.WriteAsync(stream, NullSchema, NullRows(), AvroCodec.None, 1, CancellationToken.None);
        var index = await AvroFile.ReadIndexAsync(stream, CancellationToken.None);
        await Assert.That(index.RecordCount).IsEqualTo((long)RangeCount);
        await Assert.That(index.Blocks.Count).IsEqualTo(RangeCount);
        for (var block = 0; block < index.Blocks.Count; block++)
        {
            await Assert.That(index.Blocks[block].PayloadLength).IsEqualTo(0);
            await Assert.That(index.Blocks[block].FirstRecord).IsEqualTo((long)block);
            var row = await AvroFile.ReadBlockAsync(stream, index, block).SingleAsync();
            await Assert.That(row["value"]).IsNull();
        }

        var rows = await AvroFile.ReadRangeAsync(stream, index, 0, RangeCount).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(RangeCount);
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Supplies records whose null field occupies no encoded payload bytes.</summary>
    /// <returns>Null-only records.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> NullRows()
    {
        await Task.CompletedTask;
        for (var row = 0; row < RangeCount; row++)
        {
            yield return new Dictionary<string, object?> { ["value"] = null };
        }
    }
}
