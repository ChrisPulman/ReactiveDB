// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks cumulative cell accounting across dictionary updates.</summary>
public sealed class ArrowDictionaryLimitTests
{
    /// <summary>One record follows each dictionary message.</summary>
    private const int Rows = 3;

    /// <summary>Each update and each record contributes one cell.</summary>
    private const int Cells = Rows + Rows;

    /// <summary>Dictionary field slot in the schema.</summary>
    private const int DictionarySlot = 4;

    /// <summary>Dictionary identifier shared by all updates.</summary>
    private const long Id = 1;

    /// <summary>Original value.</summary>
    private const byte Original = 11;

    /// <summary>Appended value.</summary>
    private const byte Appended = 22;

    /// <summary>Replacement value.</summary>
    private const byte Replacement = 33;

    /// <summary>Dictionary entries consume cells without reducing the available record rows.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task AcceptsExactCellAndRowLimits()
    {
        await using var source = CreateStream();
        var limits = new ArrowReadLimits(source.Length, Rows, Cells);
        var rows = await ArrowIpc.ReadStreamAsync(source, limits, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Rows);
        await Assert.That(rows[0]["v"]).IsEqualTo((int)Original);
        await Assert.That(rows[1]["v"]).IsEqualTo((int)Appended);
        await Assert.That(rows[^1]["v"]).IsEqualTo((int)Replacement);
    }

    /// <summary>Neither replacing a dictionary nor extending it refunds cells from earlier messages.</summary>
    /// <param name="cells">Budget ending just before the replacement or its record.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(Cells - 2)]
    [Arguments(Cells - 1)]
    public async Task RejectsCumulativeOverrun(int cells)
    {
        await using var source = CreateStream();
        var limits = new ArrowReadLimits(source.Length, Rows, cells);
        await using var batches = ArrowIpc.ReadBatchesAsync(source, limits, CancellationToken.None).GetAsyncEnumerator();
        await Assert.That(await batches.MoveNextAsync()).IsTrue();
        await Assert.That(await batches.MoveNextAsync()).IsTrue();
        await Assert.That(async () => await batches.MoveNextAsync()).Throws<InvalidDataException>();
    }

    /// <summary>Builds a dictionary stream with a base, a delta and a replacement.</summary>
    /// <returns>Three independently indexed records.</returns>
    private static MemoryStream CreateStream()
    {
        const int bits = 32;
        var field = ArrowFlatBuilder.IntField("v", bits, true);
        field[DictionarySlot] = new SortedDictionary<int, object> { [0] = Id };
        var batch = ArrowFlatBuilder.Batch(1, [1, 0], [0, 0, 0, sizeof(int)]);
        return new([
            .. ArrowFlatBuilder.SchemaFrame(field),
            .. Update(Original, false),
            .. ArrowFlatBuilder.BatchFrame(batch, [0, 0, 0, 0, 0, 0, 0, 0]),
            .. Update(Appended, true),
            .. ArrowFlatBuilder.BatchFrame(batch, [1, 0, 0, 0, 0, 0, 0, 0]),
            .. Update(Replacement, false),
            .. ArrowFlatBuilder.BatchFrame(batch, [0, 0, 0, 0, 0, 0, 0, 0]),
        ]);
    }

    /// <summary>Encodes one padded little-endian integer in a dictionary message.</summary>
    /// <param name="value">Value in the low byte.</param>
    /// <param name="delta">Whether to extend the current dictionary.</param>
    /// <returns>Framed message.</returns>
    private static byte[] Update(byte value, bool delta)
    {
        const byte dictionaryType = 2;
        const int deltaSlot = 2;
        byte[] body = [value, 0, 0, 0, 0, 0, 0, 0];
        var batch = ArrowFlatBuilder.Batch(1, [1, 0], [0, 0, 0, sizeof(int)]);
        var header = new SortedDictionary<int, object> { [0] = Id, [1] = batch, [deltaSlot] = delta };
        return ArrowFlatBuilder.Frame(ArrowFlatBuilder.Message(dictionaryType, header, body.Length), body);
    }
}
