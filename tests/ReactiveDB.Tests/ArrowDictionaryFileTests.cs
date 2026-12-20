// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;

namespace ReactiveDB.Tests;

/// <summary>Exercises dictionary blocks addressed by an IPC file footer.</summary>
public sealed class ArrowDictionaryFileTests
{
    /// <summary>Fixture id.</summary>
    private const long Id = 7;

    /// <summary>Fixture dictionary type.</summary>
    private const byte DictionaryType = 2;

    /// <summary>Footer slot holding the dictionary block vector.</summary>
    private const int DictionaryBlocks = 2;

    /// <summary>Fixture delta slot.</summary>
    private const int DeltaSlot = 2;

    /// <summary>Fixture dictionary slot.</summary>
    private const int DictionarySlot = 4;

    /// <summary>Fixture bits.</summary>
    private const int Bits = 32;

    /// <summary>Fixture alignment.</summary>
    private const int Alignment = 8;

    /// <summary>Fixture first.</summary>
    private const int First = 11;

    /// <summary>Fixture second.</summary>
    private const int Second = 22;

    /// <summary>Fixture trailer size.</summary>
    private const int TrailerSize = 10;

    /// <summary>Fixture version.</summary>
    private const short Version = 4;

    /// <summary>Fixture block words.</summary>
    private const int BlockWords = 3;

    /// <summary>Fixture record blocks.</summary>
    private const int RecordBlocks = 3;

    /// <summary>Reads base dictionaries and optional appended dictionary values.</summary>
    /// <param name="delta">Whether to append a delta before the record batch.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ReadsDictionaryBlocks(bool delta)
    {
        await using var input = new MemoryStream(CreateFile(delta, false, false, false));
        var rows = await ArrowIpc.ReadFileAsync(input, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["v"]).IsEqualTo(delta ? Second : First);
        input.Position = 0;
        var batch = await ArrowIpc.ReadFileBatchesAsync(input, CancellationToken.None).SingleAsync();
        await Assert.That(batch.GetValue(0, 0)).IsEqualTo(delta ? Second : First);
        await Assert.That(input.CanRead).IsTrue();
    }

    /// <summary>Rejects dictionary replacements, out-of-region blocks and incorrect message unions.</summary>
    /// <param name="replacement">Whether to append a replacement dictionary.</param>
    /// <param name="badOffset">Whether the footer points outside the message region.</param>
    /// <param name="badHeader">Whether the dictionary block contains a record batch header.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(true, false, false)]
    [Arguments(false, true, false)]
    [Arguments(false, false, true)]
    public async Task RejectsMalformedDictionaryBlocks(bool replacement, bool badOffset, bool badHeader)
    {
        await using var input = new MemoryStream(CreateFile(false, replacement, badOffset, badHeader));
        var error = await Assert.That(async () => await ArrowIpc.ReadFileAsync(input, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        if (replacement)
        {
            await Assert.That(error!.Message).Contains("dictionary batch 1");
        }
    }

    /// <summary>Builds a self-contained integer dictionary file with explicit footer block locations.</summary>
    /// <param name="delta">Whether to append a delta.</param>
    /// <param name="replacement">Whether to append a replacement.</param>
    /// <param name="badOffset">Whether to corrupt the first block location.</param>
    /// <param name="badHeader">Whether to corrupt the first message union.</param>
    /// <returns>The serialized file.</returns>
    private static byte[] CreateFile(bool delta, bool replacement, bool badOffset, bool badHeader)
    {
        var field = ArrowFlatBuilder.IntField("v", Bits, false);
        field[DictionarySlot] = new SortedDictionary<int, object> { [0] = Id, [1] = new SortedDictionary<int, object> { [0] = Bits, [1] = true } };
        var schema = ArrowFlatBuilder.Schema(field);
        var batch = ArrowFlatBuilder.Batch(1, [1, 0], [0, 0, 0, sizeof(int)]);
        var firstBody = new byte[Alignment];
        BinaryPrimitives.WriteInt32LittleEndian(firstBody, First);
        var firstHeader = new SortedDictionary<int, object> { [0] = Id, [1] = batch, [DeltaSlot] = false };
        var firstMetadata = ArrowFlatBuilder.Message(badHeader ? ArrowFlatBuilder.RecordBatchType : DictionaryType, firstHeader, firstBody.Length);
        var first = ArrowFlatBuilder.Frame(firstMetadata, firstBody);
        var secondBody = new byte[Alignment];
        BinaryPrimitives.WriteInt32LittleEndian(secondBody, Second);
        var secondMetadata = ArrowFlatBuilder.Message(DictionaryType, new() { [0] = Id, [1] = batch, [DeltaSlot] = delta }, secondBody.Length);
        var second = delta || replacement ? ArrowFlatBuilder.Frame(secondMetadata, secondBody) : [];
        var indices = new byte[Alignment];
        BinaryPrimitives.WriteInt32LittleEndian(indices, delta ? 1 : 0);
        var recordMetadata = ArrowFlatBuilder.Message(ArrowFlatBuilder.RecordBatchType, batch, indices.Length);
        var record = ArrowFlatBuilder.Frame(recordMetadata, indices);
        var dictionaryBlocks = new List<long> { badOffset ? 0 : Alignment, firstMetadata.Length + Alignment, firstBody.Length };
        if (second.Length != 0)
        {
            dictionaryBlocks.AddRange([Alignment + first.Length, secondMetadata.Length + Alignment, secondBody.Length]);
        }

        var footer = ArrowFlatWriter.Build(new()
        {
            [0] = Version,
            [1] = schema,
            [DictionaryBlocks] = new ArrowFlatStructs(dictionaryBlocks.Count / BlockWords, dictionaryBlocks.ToArray()),
            [RecordBlocks] = new ArrowFlatStructs(1, [Alignment + first.Length + second.Length, recordMetadata.Length + Alignment, indices.Length]),
        });
        var trailer = new byte[TrailerSize];
        BinaryPrimitives.WriteInt32LittleEndian(trailer, footer.Length);
        "ARROW1"u8.CopyTo(trailer.AsSpan(sizeof(int)));
        return [.. "ARROW1"u8, 0, 0, .. first, .. second, .. record, .. footer, .. trailer];
    }
}
