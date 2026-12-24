// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks compressed ORC binary values and their lifetime.</summary>
public sealed class OrcCompressedBinaryTests
{
    /// <summary>Name of the binary field.</summary>
    private const string PayloadColumn = "payload";

    /// <summary>Small compression block size used by the writer.</summary>
    private const int BlockBytes = 1_024;

    /// <summary>Length of the partial trailing block.</summary>
    private const int TailBytes = 137;

    /// <summary>Rows per stripe.</summary>
    private const int StripeRows = 2;

    /// <summary>Number of input rows.</summary>
    private const int RowCount = 5;

    /// <summary>Number of output stripes.</summary>
    private const int StripeCount = 3;

    /// <summary>Number of compression chunks in the first binary data stream.</summary>
    private const int FirstStripeBlocks = 5;

    /// <summary>Number of bytes in an ORC compression header.</summary>
    private const int HeaderBytes = 3;

    /// <summary>Bit shift for the middle byte of a block header.</summary>
    private const int MiddleShift = 8;

    /// <summary>Bit shift for the high byte of a block header.</summary>
    private const int HighShift = 16;

    /// <summary>Round-trips mixed binary entropy through small blocks and stripe boundaries.</summary>
    /// <param name="codec">Compression used by the writer.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(OrcCompression.None)]
    [Arguments(OrcCompression.Zlib)]
    [Arguments(OrcCompression.Snappy)]
    [Arguments(OrcCompression.Lzo)]
    [Arguments(OrcCompression.Lz4)]
    [Arguments(OrcCompression.Zstandard)]
    public async Task WritesBinaryBlocksAcrossStripes(OrcCompression codec)
    {
        var input = new object?[RowCount][];
        for (var index = 0; index < input.Length; index++)
        {
            var payload = new byte[(StripeRows * BlockBytes) + TailBytes];
            if ((index % StripeRows) == 0)
            {
                Array.Fill(payload, (byte)index);
            }
            else
            {
                System.Security.Cryptography.RandomNumberGenerator.Fill(payload);
            }

            input[index] = [payload];
        }

        await using var stream = new MemoryStream();
        var options = new OrcWriteOptions { Compression = codec, BlockSize = BlockBytes, StripeRows = StripeRows };
        await OrcFile.WriteAsync(stream, [new OrcColumn(PayloadColumn, OrcColumnKind.Binary)], input.ToAsyncEnumerable(), options, CancellationToken.None);
        var bytes = stream.ToArray();
        var metadata = OrcFile.ReadMetadata(bytes);
        await Assert.That(metadata.Stripes.Count).IsEqualTo(StripeCount);
        if (codec != OrcCompression.None)
        {
            await AssertFirstStripeBlocksAsync(bytes, metadata.Stripes[0]);
        }

        stream.Position = 0;
        var rows = await OrcFile.ReadAsync(stream, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(input.Length);
        for (var index = 0; index < input.Length; index++)
        {
            await Assert.That((byte[])rows[index][PayloadColumn]!).IsEquivalentTo((byte[])input[index][0]!, TUnit.Assertions.Enums.CollectionOrdering.Matching);
        }

        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Reads large repeating binary values without changing retained results.</summary>
    /// <param name="codec">ORC compression kind.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments(2)]
    [Arguments(3)]
    [Arguments(4)]
    [Arguments(5)]
    public async Task RetainedBinaryValues(int codec)
    {
        const int binaryKind = 8;
        const int entrySize = 65_536;
        const int count = 3;
        byte[] markers = [0x31, 0x82, 0xe3];
        var expected = new byte[count][];
        var data = new byte[count * entrySize];
        for (var i = 0; i < count; i++)
        {
            expected[i] = new byte[entrySize];
            Array.Fill(expected[i], markers[i]);
            expected[i].CopyTo(data, i * entrySize);
        }

        // RLEv1: three equal unsigned lengths, each 65,536 bytes.
        byte[] lengths = [0, 0, 0x80, 0x80, 0x04];
        byte[] retained;
        await using (var stream = OrcFixture.Single(binaryKind, count, data, lengths: lengths, codec: codec))
        await using (var reader = OrcFile.ReadAsync(stream, CancellationToken.None).GetAsyncEnumerator())
        {
            await Assert.That(await reader.MoveNextAsync()).IsTrue();
            retained = (byte[])reader.Current["v"]!;
            await Assert.That(retained.SequenceEqual(expected[0])).IsTrue();

            await Assert.That(await reader.MoveNextAsync()).IsTrue();
            var second = (byte[])reader.Current["v"]!;
            await Assert.That(second.SequenceEqual(expected[1])).IsTrue();
            second[0] = 0;
            await Assert.That(retained.SequenceEqual(expected[0])).IsTrue();

            await Assert.That(await reader.MoveNextAsync()).IsTrue();
            var third = (byte[])reader.Current["v"]!;
            await Assert.That(third.SequenceEqual(expected[2])).IsTrue();
            await Assert.That(retained.SequenceEqual(expected[0])).IsTrue();
            await Assert.That(await reader.MoveNextAsync()).IsFalse();
        }

        await Assert.That(retained.SequenceEqual(expected[0])).IsTrue();
    }

    /// <summary>Walks the first data stream's expected block headers without decoding their payloads.</summary>
    /// <param name="bytes">Written file.</param>
    /// <param name="stripe">First stripe metadata.</param>
    /// <returns>Verification completion.</returns>
    private static async Task AssertFirstStripeBlocksAsync(byte[] bytes, OrcStripe stripe)
    {
        var position = checked((int)(stripe.Offset + stripe.IndexLength));
        var end = checked((int)(stripe.Offset + stripe.IndexLength + stripe.DataLength));
        for (var index = 0; index < FirstStripeBlocks; index++)
        {
            await Assert.That(position + HeaderBytes <= end).IsTrue();
            var header = bytes[position] | (bytes[position + 1] << MiddleShift) | (bytes[position + StripeRows] << HighShift);
            var length = header >> 1;
            await Assert.That(length > 0).IsTrue();
            position += HeaderBytes + length;
            await Assert.That(position <= end).IsTrue();
        }

        // The binary-length stream follows the five framed data blocks.
        await Assert.That(position < end).IsTrue();
    }
}
