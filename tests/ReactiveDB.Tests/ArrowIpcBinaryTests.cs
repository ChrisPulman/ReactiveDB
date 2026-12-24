// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;

namespace ReactiveDB.Tests;

/// <summary>Independent binary fixtures, writer output and offset validation.</summary>
public sealed class ArrowIpcBinaryTests
{
    /// <summary>Binary column name.</summary>
    private const string Column = "bytes";

    /// <summary>Integer column name.</summary>
    private const string Number = "number";

    /// <summary>Text column name.</summary>
    private const string Text = "text";

    /// <summary>Multibyte text value.</summary>
    private const string TextValue = "東京";

    /// <summary>Rows per independent nonempty batch.</summary>
    private const int BatchRows = 3;

    /// <summary>Copies of the nonempty batch in the stream.</summary>
    private const int BatchCopies = 2;

    /// <summary>Index of the null row in a batch.</summary>
    private const int NullRow = 2;

    /// <summary>IPC body buffer alignment.</summary>
    private const int Alignment = 8;

    /// <summary>Aligned offsets buffer position.</summary>
    private const int OffsetsPosition = 8;

    /// <summary>Second offset position within the fixture body.</summary>
    private const int SecondOffsetPosition = 12;

    /// <summary>Rows in the sliced fixture.</summary>
    private const int SliceRows = 2;

    /// <summary>Data length of the sliced fixture.</summary>
    private const int SliceLength = 3;

    /// <summary>Offset buffer length of the sliced fixture.</summary>
    private const int SliceOffsetBytes = 12;

    /// <summary>Binary type union identifier.</summary>
    private const byte BinaryType = 4;

    /// <summary>First aligned data buffer position.</summary>
    private const int DataPosition = 16;

    /// <summary>Single maximum byte expectation.</summary>
    private static readonly byte[] MaximumByte = [byte.MaxValue];

    /// <summary>First snapshot expectation.</summary>
    private static readonly byte[] ZeroByte = [0];

    /// <summary>Second snapshot expectation.</summary>
    private static readonly byte[] OneByte = [1];

    /// <summary>Arbitrary bytes including invalid UTF-8 and embedded zero.</summary>
    private static readonly byte[] Payload = [0, 255, 128, 192, 0, 254];

    /// <summary>Reads independently generated stream and file fixtures.</summary>
    /// <param name="file">Whether to read the file format.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ReadsIndependentBinary(bool file)
    {
        await using var stream = new MemoryStream(await ArrowIpcTests.ReadFixtureAsync(file ? "binary.arrow" : "binary.arrows"));
        var rows = await ReadAsync(stream, file);
        await Assert.That(rows.Length).IsEqualTo(file ? BatchRows : BatchRows * BatchCopies);
        for (var index = 0; index < rows.Length; index += BatchRows)
        {
            await Assert.That(((byte[])rows[index][Column]!).SequenceEqual(Payload)).IsTrue();
            await Assert.That((byte[])rows[index + 1][Column]!).IsEmpty();
            await Assert.That(rows[index + NullRow][Column]).IsNull();
        }
    }

    /// <summary>Writes binary, UTF-8 and integer columns across a batch boundary.</summary>
    /// <param name="file">Whether to write the file format.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task RoundTripsMixedBatches(bool file)
    {
        const int Count = 4097;
        var input = new IReadOnlyDictionary<string, object?>[Count];
        for (var index = 0; index < input.Length; index++)
        {
            var bytes = (index % BatchRows) switch
            {
                0 => Payload,
                1 => Array.Empty<byte>(),
                _ => null,
            };
            input[index] = new Dictionary<string, object?> { [Column] = bytes, [Text] = TextValue, [Number] = index };
        }

        Dictionary<string, Type> schema = new() { [Column] = typeof(byte[]), [Text] = typeof(string), [Number] = typeof(int) };
        await using var stream = new MemoryStream();
        var written = file
            ? await ArrowIpc.WriteFileAsync(input.ToAsyncEnumerable(), schema, stream, CancellationToken.None)
            : await ArrowIpc.WriteStreamAsync(input.ToAsyncEnumerable(), schema, stream, CancellationToken.None);
        await Assert.That(written).IsEqualTo((long)Count);
        stream.Position = 0;
        var actual = await ReadAsync(stream, file);
        await Assert.That(actual.Length).IsEqualTo(Count);
        for (var index = 0; index < actual.Length; index++)
        {
            await Assert.That(actual[index][Text]).IsEqualTo(TextValue);
            await Assert.That(actual[index][Number]).IsEqualTo(index);
            if (input[index][Column] is byte[] expected)
            {
                await Assert.That(((byte[])actual[index][Column]!).SequenceEqual(expected)).IsTrue();
            }
            else
            {
                await Assert.That(actual[index][Column]).IsNull();
            }
        }

        var first = (byte[])actual[0][Column]!;
        first[0] = byte.MaxValue;
        await Assert.That(((byte[])actual[BatchRows][Column]!)[0]).IsEqualTo(Payload[0]);
    }

    /// <summary>Rejects truncated, negative, decreasing, and out-of-range offsets even for null slots.</summary>
    /// <param name="start">First offset.</param>
    /// <param name="end">Second offset.</param>
    /// <param name="length">Offset buffer length.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(0, 1, 4)]
    [Arguments(-1, 1, 8)]
    [Arguments(1, 0, 8)]
    [Arguments(0, 2, 8)]
    public async Task RejectsMalformedOffsets(int start, int end, int length)
    {
        var body = new byte[DataPosition + Alignment];
        BinaryPrimitives.WriteInt32LittleEndian(body.AsSpan(OffsetsPosition), start);
        BinaryPrimitives.WriteInt32LittleEndian(body.AsSpan(SecondOffsetPosition), end);
        var batch = ArrowFlatBuilder.Batch(1, [1, 1], [0, 1, OffsetsPosition, length, DataPosition, 1]);
        await using var stream = new MemoryStream([
            .. ArrowFlatBuilder.SchemaFrame(ArrowFlatBuilder.Field(Column, BinaryType, true)),
            .. ArrowFlatBuilder.BatchFrame(batch, body),
        ]);
        await Assert.That(async () => await ReadAsync(stream, false)).Throws<FormatException>();
    }

    /// <summary>Accepts a nonzero base offset and ignores bytes belonging to null values.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ReadsSlicedBinary()
    {
        var body = new byte[DataPosition + Alignment];
        body[0] = 1;
        BinaryPrimitives.WriteInt32LittleEndian(body.AsSpan(OffsetsPosition), 1);
        BinaryPrimitives.WriteInt32LittleEndian(body.AsSpan(SecondOffsetPosition), SliceRows);
        BinaryPrimitives.WriteInt32LittleEndian(body.AsSpan(DataPosition), SliceLength);
        const int ValuesPosition = 24;
        Array.Resize(ref body, ValuesPosition + Alignment);
        body[ValuesPosition + 1] = byte.MaxValue;
        var batch = ArrowFlatBuilder.Batch(SliceRows, [SliceRows, 1], [0, 1, OffsetsPosition, SliceOffsetBytes, ValuesPosition, SliceLength]);
        await using var stream = new MemoryStream([
            .. ArrowFlatBuilder.SchemaFrame(ArrowFlatBuilder.Field(Column, BinaryType, true)),
            .. ArrowFlatBuilder.BatchFrame(batch, body),
        ]);
        var actual = await ReadAsync(stream, false);
        await Assert.That(((byte[])actual[0][Column]!).AsSpan().SequenceEqual(MaximumByte)).IsTrue();
        await Assert.That(actual[1][Column]).IsNull();
    }

    /// <summary>Snapshots mutable input bytes before the producer reuses its buffer.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task SnapshotsInputBytes()
    {
        await using var stream = new MemoryStream();
        _ = await ArrowIpc.WriteStreamAsync(ReusedBuffer(), new Dictionary<string, Type> { [Column] = typeof(byte[]) }, stream, CancellationToken.None);
        stream.Position = 0;
        var rows = await ReadAsync(stream, false);
        await Assert.That(((byte[])rows[0][Column]!).AsSpan().SequenceEqual(ZeroByte)).IsTrue();
        await Assert.That(((byte[])rows[1][Column]!).AsSpan().SequenceEqual(OneByte)).IsTrue();
    }

    /// <summary>Produces two rows by reusing one byte buffer.</summary>
    /// <returns>Mutable source rows.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ReusedBuffer()
    {
        await Task.CompletedTask;
        byte[] bytes = [0];
        yield return new Dictionary<string, object?> { [Column] = bytes };
        bytes[0] = 1;
        yield return new Dictionary<string, object?> { [Column] = bytes };
    }

    /// <summary>Materializes either IPC representation.</summary>
    /// <param name="stream">IPC input.</param>
    /// <param name="file">Whether the input is a file.</param>
    /// <returns>The materialized rows.</returns>
    private static async Task<IReadOnlyDictionary<string, object?>[]> ReadAsync(Stream stream, bool file) => await (file
        ? ArrowIpc.ReadFileAsync(stream, CancellationToken.None)
        : ArrowIpc.ReadStreamAsync(stream, CancellationToken.None)).ToArrayAsync();
}
