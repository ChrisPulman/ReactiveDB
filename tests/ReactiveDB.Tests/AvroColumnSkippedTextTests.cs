// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Checks validation of skipped UTF-8 string fields in indexed projections.</summary>
public sealed class AvroColumnSkippedTextTests
{
    /// <summary>One less than the skip decoder buffer size.</summary>
    private const int PrefixLength = 4095;

    /// <summary>Additional multibyte characters in the large fixture.</summary>
    private const int MultibyteCount = 1000;

    /// <summary>Number of valid fixture records.</summary>
    private const int RecordCount = 3;

    /// <summary>Identifier of the last valid record.</summary>
    private const int LastId = 2;

    /// <summary>Selected identifier column.</summary>
    private const string Id = "id";

    /// <summary>Skipped string column.</summary>
    private const string Text = "text";

    /// <summary>Physical writer schema.</summary>
    private const string Schema = """{"type":"record","name":"Row","fields":[{"name":"id","type":"int"},{"name":"text","type":"string"}]}""";

    /// <summary>Skips empty, short and multibyte strings across the decoder buffer boundary.</summary>
    /// <param name="logical">Whether to use the logical projection API.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task SkipsValidTextAcrossBuffers(bool logical)
    {
        var large = $"{new string('a', PrefixLength)}é{new string('界', MultibyteCount)}";
        IReadOnlyDictionary<string, object?>[] records =
        [
            new Dictionary<string, object?> { [Id] = 0, [Text] = string.Empty },
            new Dictionary<string, object?> { [Id] = 1, [Text] = "small" },
            new Dictionary<string, object?> { [Id] = LastId, [Text] = large },
        ];
        await using var stream = await WriteAsync(records);
        var index = await AvroFile.ReadIndexAsync(stream, CancellationToken.None);
        var result = logical
            ? AvroFile.ReadColumnsLogicalAsync(stream, index, [Id], CancellationToken.None)
            : AvroFile.ReadColumnsAsync(stream, index, [Id], CancellationToken.None);
        var rows = await result.ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(RecordCount);
        for (var i = 0; i < rows.Length; i++)
        {
            await Assert.That(rows[i].Count).IsEqualTo(1);
            await Assert.That(rows[i][Id]).IsEqualTo(i);
        }

        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Skipped malformed UTF-8 still raises the decoder error.</summary>
    /// <param name="logical">Whether to use the logical projection API.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task InvalidSkippedUtf8IsRejected(bool logical)
    {
        IReadOnlyDictionary<string, object?>[] records = [new Dictionary<string, object?> { [Id] = 0, [Text] = "abc" }];
        await using var stream = await WriteAsync(records);
        var index = await AvroFile.ReadIndexAsync(stream, CancellationToken.None);
        const int stringBytesOffset = 2;
        stream.Position = index.Blocks[0].PayloadOffset + stringBytesOffset;
        stream.WriteByte(byte.MaxValue);
        var result = logical
            ? AvroFile.ReadColumnsLogicalAsync(stream, index, [Id], CancellationToken.None)
            : AvroFile.ReadColumnsAsync(stream, index, [Id], CancellationToken.None);
        await Assert.That(async () => await result.ToArrayAsync()).Throws<DecoderFallbackException>();
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Rejects a truncated string-length varint and a length exceeding the available bytes.</summary>
    /// <param name="truncatedPrefix">Whether the length varint itself ends prematurely.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task TruncatedSkippedStringIsRejected(bool truncatedPrefix)
    {
        const byte continuation = 0x80;
        const byte lengthForSevenBytes = 14;
        IReadOnlyDictionary<string, object?>[] records =
        [new Dictionary<string, object?> { [Id] = 0, [Text] = truncatedPrefix ? string.Empty : "abc" }];
        await using var stream = await WriteAsync(records);
        var index = await AvroFile.ReadIndexAsync(stream, CancellationToken.None);
        stream.Position = index.Blocks[0].PayloadOffset + 1;
        stream.WriteByte(truncatedPrefix ? continuation : lengthForSevenBytes);
        var result = AvroFile.ReadColumnsAsync(stream, index, [Id], CancellationToken.None);
        await Assert.That(async () => await result.ToArrayAsync()).Throws<EndOfStreamException>();
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Writes physical values in one uncompressed object-container block.</summary>
    /// <param name="records">Source records.</param>
    /// <returns>Seekable caller-owned container.</returns>
    private static async Task<MemoryStream> WriteAsync(IReadOnlyDictionary<string, object?>[] records)
    {
        var stream = new MemoryStream();
        await AvroFile.WriteAsync(stream, Schema, records.ToAsyncEnumerable(), AvroCodec.None, RecordCount, CancellationToken.None);
        stream.Position = 0;
        return stream;
    }
}
