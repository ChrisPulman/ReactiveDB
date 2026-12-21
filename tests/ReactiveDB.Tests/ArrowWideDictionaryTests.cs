// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;

namespace ReactiveDB.Tests;

/// <summary>Wide dictionary values and shared dictionary physical compatibility.</summary>
public sealed class ArrowWideDictionaryTests
{
    /// <summary>Dictionary message tag.</summary>
    private const byte DictionaryTag = 2;

    /// <summary>Large UTF-8 logical tag.</summary>
    private const byte LargeUtf8Tag = 20;

    /// <summary>Fixed binary logical tag.</summary>
    private const byte FixedBinaryTag = 15;

    /// <summary>Shared dictionary identifier.</summary>
    private const long DictionaryId = 7L;

    /// <summary>Encoded payload length.</summary>
    private const int PayloadLength = 2;

    /// <summary>Expected UTF-8 payload.</summary>
    private static readonly byte[] Payload = [(byte)'h', (byte)'i'];

    /// <summary>Reads values whose dictionary uses 64-bit offsets.</summary>
    /// <param name="kind">The Arrow logical type tag.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments((byte)19)]
    [Arguments((byte)20)]
    public async Task ReadsWideDictionary(byte kind)
    {
        const int offsetsLength = 16;
        var body = new byte[24];
        BinaryPrimitives.WriteInt64LittleEndian(body.AsSpan(sizeof(long)), PayloadLength);
        body[offsetsLength] = Payload[0];
        body[offsetsLength + 1] = Payload[1];
        var values = ArrowFlatBuilder.Batch(1, [1, 0], [0, 0, 0, offsetsLength, offsetsLength, PayloadLength]);
        var dictionary = ArrowFlatBuilder.Frame(ArrowFlatBuilder.Message(DictionaryTag, new() { [0] = DictionaryId, [1] = values }, body.Length), body);
        var indices = ArrowFlatBuilder.BatchFrame(ArrowFlatBuilder.Batch(1, [1, 0], [0, 0, 0, sizeof(int)]), new byte[sizeof(long)]);
        await using var stream = new MemoryStream([.. ArrowFlatBuilder.SchemaFrame(Field("value", kind, 0)), .. dictionary, .. indices]);
        var result = await ArrowIpc.ReadBatchesAsync(stream, CancellationToken.None).SingleAsync();
        if (kind == LargeUtf8Tag)
        {
            await Assert.That(result.GetValue(0, 0)).IsEqualTo("hi");
        }
        else
        {
            await Assert.That(((byte[])result.GetValue(0, 0)!).SequenceEqual(Payload)).IsTrue();
        }
    }

    /// <summary>Rejects shared dictionary identifiers with incompatible physical layouts.</summary>
    /// <param name="firstKind">First logical type.</param>
    /// <param name="secondKind">Second logical type.</param>
    /// <param name="firstWidth">First fixed width.</param>
    /// <param name="secondWidth">Second fixed width.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments((byte)19, (byte)4, 0, 0)]
    [Arguments((byte)20, (byte)5, 0, 0)]
    [Arguments((byte)15, (byte)15, 2, 4)]
    public async Task RejectsIncompatibleSharedDictionary(byte firstKind, byte secondKind, int firstWidth, int secondWidth)
    {
        var schema = ArrowFlatBuilder.SchemaFrame(Field("a", firstKind, firstWidth), Field("b", secondKind, secondWidth));
        var values = ArrowFlatBuilder.Batch(0, [0, 0], [0, 0, 0, 0]);
        var dictionary = ArrowFlatBuilder.Frame(ArrowFlatBuilder.Message(DictionaryTag, new() { [0] = DictionaryId, [1] = values }, 0), []);
        await using var stream = new MemoryStream([.. schema, .. dictionary]);
        var error = await Assert.That(() => ArrowIpcTests.ReadAllAsync(stream, CancellationToken.None)).Throws<FormatException>();
        await Assert.That(error!.Message).Contains("incompatible value types");
    }

    /// <summary>Creates a dictionary encoded field.</summary>
    /// <param name="name">Column name.</param>
    /// <param name="kind">Logical type tag.</param>
    /// <param name="width">Fixed binary width.</param>
    /// <returns>Field metadata.</returns>
    private static SortedDictionary<int, object> Field(string name, byte kind, int width)
    {
        var field = ArrowFlatBuilder.Field(name, kind, true);
        if (kind == FixedBinaryTag)
        {
            field[3] = new SortedDictionary<int, object> { [0] = width };
        }

        field[4] = new SortedDictionary<int, object> { [0] = DictionaryId };
        return field;
    }
}
