// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Reads wide-offset Arrow binary and UTF-8 values.</summary>
public sealed class ArrowWideVariableTests
{
    /// <summary>Arrow LargeBinary union discriminator.</summary>
    private const byte LargeBinary = 19;

    /// <summary>Arrow LargeUtf8 union discriminator.</summary>
    private const byte LargeUtf8 = 20;

    /// <summary>Number of values in each nullable fixture.</summary>
    private const int RowCount = 4;

    /// <summary>Index of the null value.</summary>
    private const int NullRow = 2;

    /// <summary>Index of the final value.</summary>
    private const int LastRow = 3;

    /// <summary>Length of the unused data prefix.</summary>
    private const int PrefixLength = 2;

    /// <summary>End of the first binary value.</summary>
    private const int BinaryFirstEnd = 5;

    /// <summary>End of the last binary value.</summary>
    private const int BinaryLastEnd = 7;

    /// <summary>End of the first UTF-8 value.</summary>
    private const int TextFirstEnd = 8;

    /// <summary>End of the last UTF-8 value.</summary>
    private const int TextLastEnd = 10;

    /// <summary>First binary value, including invalid UTF-8 bytes.</summary>
    private static readonly byte[] FirstBinary = [0, 255, 128];

    /// <summary>Last binary value, including an embedded zero.</summary>
    private static readonly byte[] LastBinary = [42, 0];

    /// <summary>Reads sliced binary data with empty and null values through both reader APIs.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ReadsLargeBinaryAsync()
    {
        byte[] data = [9, 9, 0, 255, 128, 42, 0];
        var bytes = ArrowWideFixture.Stream(LargeBinary, RowCount, data, [PrefixLength, BinaryFirstEnd, BinaryFirstEnd, BinaryFirstEnd, BinaryLastEnd], validity: [0x0B], nullCount: 1);
        await using var batchStream = new MemoryStream(bytes);
        var batch = await ArrowIpc.ReadBatchesAsync(batchStream, CancellationToken.None).SingleAsync();
        await Assert.That(batch.GetName(0)).IsEqualTo("v");
        await Assert.That(((byte[])batch.GetValue(0, 0)!).SequenceEqual(FirstBinary)).IsTrue();
        await Assert.That((byte[])batch.GetValue(1, 0)!).IsEmpty();
        await Assert.That(batch.GetValue(NullRow, 0)).IsNull();
        await Assert.That(((byte[])batch.GetValue(LastRow, 0)!).SequenceEqual(LastBinary)).IsTrue();

        await using var rowStream = new MemoryStream(bytes);
        var rows = await ArrowIpc.ReadStreamAsync(rowStream, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(RowCount);
        await Assert.That(((byte[])rows[0]["v"]!).SequenceEqual(FirstBinary)).IsTrue();
        await Assert.That((byte[])rows[1]["v"]!).IsEmpty();
        await Assert.That(rows[NullRow]["v"]).IsNull();
        await Assert.That(((byte[])rows[LastRow]["v"]!).SequenceEqual(LastBinary)).IsTrue();
    }

    /// <summary>Reads sliced multibyte UTF-8 data with empty and null values through both reader APIs.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ReadsLargeUtf8Async()
    {
        var data = "xx東京é"u8.ToArray();
        var bytes = ArrowWideFixture.Stream(LargeUtf8, RowCount, data, [PrefixLength, TextFirstEnd, TextFirstEnd, TextFirstEnd, TextLastEnd], validity: [0x0B], nullCount: 1);
        await using var batchStream = new MemoryStream(bytes);
        var batch = await ArrowIpc.ReadBatchesAsync(batchStream, CancellationToken.None).SingleAsync();
        await Assert.That(batch.GetName(0)).IsEqualTo("v");
        await Assert.That(batch.GetValue(0, 0)).IsEqualTo("東京");
        await Assert.That(batch.GetValue(1, 0)).IsEqualTo(string.Empty);
        await Assert.That(batch.GetValue(NullRow, 0)).IsNull();
        await Assert.That(batch.GetValue(LastRow, 0)).IsEqualTo("é");

        await using var rowStream = new MemoryStream(bytes);
        var rows = await ArrowIpc.ReadStreamAsync(rowStream, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(RowCount);
        await Assert.That(rows[0]["v"]).IsEqualTo("東京");
        await Assert.That(rows[1]["v"]).IsEqualTo(string.Empty);
        await Assert.That(rows[NullRow]["v"]).IsNull();
        await Assert.That(rows[LastRow]["v"]).IsEqualTo("é");
    }

    /// <summary>Accepts an empty record batch for each wide variable-length type.</summary>
    /// <param name="kind">Arrow type discriminator.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(LargeBinary)]
    [Arguments(LargeUtf8)]
    public async Task ReadsEmptyBatchAsync(byte kind)
    {
        var bytes = ArrowWideFixture.Stream(kind, 0, [], [0]);
        await using var batchStream = new MemoryStream(bytes);
        var batch = await ArrowIpc.ReadBatchesAsync(batchStream, CancellationToken.None).SingleAsync();
        await Assert.That(batch.Length).IsEqualTo(0);
        await Assert.That(batch.GetName(0)).IsEqualTo("v");

        await using var rowStream = new MemoryStream(bytes);
        var rows = await ArrowIpc.ReadStreamAsync(rowStream, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows).IsEmpty();
    }
}
