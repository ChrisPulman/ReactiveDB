// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Independent FixedSizeBinary stream and malformed buffer coverage.</summary>
public sealed class ArrowFixedBinaryTests
{
    /// <summary>FixedSizeBinary union discriminator.</summary>
    private const byte FixedBinary = 15;

    /// <summary>Validity bitmap with the first and third slots set.</summary>
    private const byte FirstAndThirdValid = 5;

    /// <summary>Number of rows in the two-slot fixtures.</summary>
    private const int TwoRows = 2;

    /// <summary>Length of the incomplete two-slot value buffer.</summary>
    private const int TruncatedLength = 5;

    /// <summary>First expected binary value.</summary>
    private static readonly byte[] FirstValue = [0, 255, 128];

    /// <summary>Last expected binary value.</summary>
    private static readonly byte[] LastValue = [1, 2, 3];

    /// <summary>Reads fixed-width values around a null slot and preserves byte order.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ReadsValuesAndNullAsync()
    {
        const int width = 3;
        const int count = 3;
        byte[] data = [0, 255, 128, 9, 8, 7, 1, 2, 3];
        await using var stream = new MemoryStream(ArrowWideFixture.Stream(FixedBinary, count, data, width: width, validity: [FirstAndThirdValid], nullCount: 1));
        var rows = await ArrowIpcTests.ReadAllAsync(stream, CancellationToken.None);
        await Assert.That(rows.Count).IsEqualTo(count);
        await Assert.That(((byte[])rows[0]["v"]!).SequenceEqual(FirstValue)).IsTrue();
        await Assert.That(rows[1]["v"]).IsNull();
        await Assert.That(((byte[])rows[2]["v"]!).SequenceEqual(LastValue)).IsTrue();
    }

    /// <summary>Reads zero-width values as empty byte arrays, while retaining nulls.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ReadsZeroWidthAsync()
    {
        await using var stream = new MemoryStream(ArrowWideFixture.Stream(FixedBinary, TwoRows, [], width: 0, validity: [1], nullCount: 1));
        var rows = await ArrowIpcTests.ReadAllAsync(stream, CancellationToken.None);
        await Assert.That(rows.Count).IsEqualTo(TwoRows);
        await Assert.That((byte[])rows[0]["v"]!).IsEmpty();
        await Assert.That(rows[1]["v"]).IsNull();
    }

    /// <summary>An omitted width uses the Arrow default of zero.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ReadsDefaultWidthAsync()
    {
        await using var stream = new MemoryStream(ArrowWideFixture.Stream(FixedBinary, 1, []));
        var rows = await ArrowIpcTests.ReadAllAsync(stream, CancellationToken.None);
        await Assert.That(rows.Count).IsEqualTo(1);
        await Assert.That((byte[])rows[0]["v"]!).IsEmpty();
    }

    /// <summary>Rejects an inconsistent batch before exporting a truncated fixed-width value.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsInconsistentExportWidth()
    {
        var field = new ArrowIpcField("v", true, ArrowIpcField.BinaryWidth, false, false) { FixedBinaryWidth = 1 };
        var batch = new ArrowManagedBatch([field], [[Array.Empty<byte>()]], 0, 1);
        await using var destination = new MemoryStream();
        await Assert.That(async () => await ArrowIpc.WriteStreamAsync(batch, destination, CancellationToken.None)).Throws<ArgumentException>();
    }

    /// <summary>Rejects negative byte widths in the schema.</summary>
    /// <param name="width">Invalid byte width.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(-1)]
    [Arguments(int.MinValue)]
    public async Task RejectsNegativeWidthAsync(int width)
    {
        await using var stream = new MemoryStream(ArrowWideFixture.Stream(FixedBinary, 1, [], width: width));
        await Assert.That(() => ArrowIpcTests.ReadAllAsync(stream, CancellationToken.None)).Throws<FormatException>();
    }

    /// <summary>Rejects a value buffer that cannot contain every fixed-width slot, including null slots.</summary>
    /// <param name="validity">Validity bitmap.</param>
    /// <param name="nullCount">Declared null count.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments((byte)3, 0)]
    [Arguments((byte)1, 1)]
    public async Task RejectsTruncatedBufferAsync(byte validity, int nullCount)
    {
        const int width = 3;
        await using var stream = new MemoryStream(ArrowWideFixture.Stream(FixedBinary, TwoRows, new byte[TruncatedLength], width: width, validity: [validity], nullCount: nullCount));
        await Assert.That(() => ArrowIpcTests.ReadAllAsync(stream, CancellationToken.None)).Throws<FormatException>();
    }

    /// <summary>Rejects a width and row count whose product exceeds an addressable buffer.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsOverflowingBufferLengthAsync()
    {
        await using var stream = new MemoryStream(ArrowWideFixture.Stream(FixedBinary, TwoRows, [], width: int.MaxValue));
        await Assert.That(() => ArrowIpcTests.ReadAllAsync(stream, CancellationToken.None)).Throws<FormatException>();
    }
}
