// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Tests ORC byte runs and bit streams through the public reader.</summary>
public sealed class OrcByteTests
{
    /// <summary>Byte Rows.</summary>
    private const int ByteRows = 6;

    /// <summary>Bit Rows.</summary>
    private const int BitRows = 10;

    /// <summary>Null Rows.</summary>
    private const int NullRows = 3;

    /// <summary>Boolean column.</summary>
    private const int BooleanKind = 0;

    /// <summary>Signed byte column.</summary>
    private const int ByteKind = 1;

    /// <summary>Decodes consecutive literal and repeated byte runs, preserving signed bytes.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ReadsByteRuns()
    {
        // Two literal values followed by three repeated values and one final literal.
        await using var stream = OrcFixture.Single(ByteKind, ByteRows, Convert.FromHexString("FE807F00FFFF01"));
        var rows = await OrcFile.ReadAsync(stream, CancellationToken.None).ToArrayAsync();
        sbyte[] expected = [sbyte.MinValue, sbyte.MaxValue, -1, -1, -1, 1];
        await Assert.That(rows.Length).IsEqualTo(expected.Length);
        for (var i = 0; i < expected.Length; i++)
        {
            await Assert.That(rows[i]["v"]).IsEqualTo((object)expected[i]);
        }
    }

    /// <summary>Decodes boolean bits most significant first, crossing a byte boundary.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ReadsBooleanBitsAcrossBytes()
    {
        await using var stream = OrcFixture.Single(BooleanKind, BitRows, Convert.FromHexString("FEA580"));
        var rows = await OrcFile.ReadAsync(stream, CancellationToken.None).ToArrayAsync();
        bool[] expected = [true, false, true, false, false, true, false, true, true, false];
        await Assert.That(rows.Length).IsEqualTo(expected.Length);
        for (var i = 0; i < expected.Length; i++)
        {
            await Assert.That(rows[i]["v"]).IsEqualTo((object)expected[i]);
        }
    }

    /// <summary>Applies PRESENT bits before reading the compacted data stream.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ReadsNullsAndCompactedValues()
    {
        await using var stream = OrcFixture.Single(ByteKind, BitRows, Convert.FromHexString("FB0102FEFF80"), present: Convert.FromHexString("FEA580"));
        var rows = await OrcFile.ReadAsync(stream, CancellationToken.None).ToArrayAsync();
        object?[] expected = [(sbyte)1, null, (sbyte)2, null, null, (sbyte)-2, null, (sbyte)-1, sbyte.MinValue, null];
        await Assert.That(rows.Length).IsEqualTo(expected.Length);
        for (var i = 0; i < expected.Length; i++)
        {
            await Assert.That(rows[i]["v"]).IsEqualTo(expected[i]);
        }
    }

    /// <summary>Accepts all-null and zero-row columns with no data bytes.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ReadsEmptyAndAllNullColumns()
    {
        await using var allNull = OrcFixture.Single(ByteKind, NullRows, [], present: Convert.FromHexString("FF00"));
        var rows = await OrcFile.ReadAsync(allNull, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(NullRows);
        foreach (var row in rows)
        {
            await Assert.That(row["v"]).IsNull();
        }

        await using var empty = OrcFixture.Single(ByteKind, 0, []);
        var emptyRows = await OrcFile.ReadAsync(empty, CancellationToken.None).ToArrayAsync();
        await Assert.That(emptyRows.Length).IsEqualTo(0);
    }

    /// <summary>Rejects incomplete, overflowing, and trailing byte runs.</summary>
    /// <param name="data">Encoded DATA stream as hexadecimal.</param>
    /// <param name="count">Expected number of values.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("", 1)]
    [Arguments("00", NullRows)]
    [Arguments("FE01", 2)]
    [Arguments("0001", 2)]
    [Arguments("FE0102", 1)]
    [Arguments("FF0100", 1)]
    public async Task RejectsMalformedByteRuns(string data, int count)
    {
        await using var stream = OrcFixture.Single(ByteKind, count, Convert.FromHexString(data));
        await Assert.That(async () => await OrcFile.ReadAsync(stream, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }

    /// <summary>Rejects malformed PRESENT and boolean bit-stream byte runs.</summary>
    /// <param name="data">Encoded stream as hexadecimal.</param>
    /// <param name="present">Whether the malformed stream is PRESENT.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("00", false)]
    [Arguments("FE80", false)]
    [Arguments("FF8000", false)]
    [Arguments("0000", false)]
    [Arguments("00", true)]
    [Arguments("FE80", true)]
    [Arguments("FF8000", true)]
    [Arguments("0000", true)]
    public async Task RejectsMalformedBitRuns(string data, bool present)
    {
        var bytes = Convert.FromHexString(data);
        await using var stream = present
            ? OrcFixture.Single(ByteKind, 1, Convert.FromHexString("FF01"), present: bytes)
            : OrcFixture.Single(BooleanKind, 1, bytes);
        await Assert.That(async () => await OrcFile.ReadAsync(stream, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }
}
