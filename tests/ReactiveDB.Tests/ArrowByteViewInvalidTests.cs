// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using static ReactiveDB.Tests.ArrowFlatBuilder;

namespace ReactiveDB.Tests;

/// <summary>Validates independently encoded malformed Arrow byte-view descriptors.</summary>
public sealed class ArrowByteViewInvalidTests
{
    /// <summary>Valid external text payload.</summary>
    private const string ValidText = "abcdefghijklm";

    /// <summary>Arrow BinaryView discriminator.</summary>
    private const byte BinaryView = 23;

    /// <summary>Arrow Utf8View discriminator.</summary>
    private const byte Utf8View = 24;

    /// <summary>Bytes in a view descriptor.</summary>
    private const int DescriptorSize = 16;

    /// <summary>External buffer index position.</summary>
    private const int IndexPosition = 8;

    /// <summary>External data offset position.</summary>
    private const int OffsetPosition = 12;

    /// <summary>Prefix position and size.</summary>
    private const int PrefixSize = 4;

    /// <summary>Record batch variadic buffer counts slot.</summary>
    private const int VariadicCountsSlot = 4;

    /// <summary>Invalid external buffer index case.</summary>
    private const int InvalidIndex = 0;

    /// <summary>Negative external buffer index case.</summary>
    private const int NegativeIndex = 1;

    /// <summary>Negative external offset case.</summary>
    private const int NegativeOffset = 2;

    /// <summary>External range past the data buffer case.</summary>
    private const int InvalidOffset = 3;

    /// <summary>Negative value length case.</summary>
    private const int NegativeLength = 4;

    /// <summary>Incorrect external prefix case.</summary>
    private const int InvalidPrefix = 5;

    /// <summary>Incomplete descriptor case.</summary>
    private const int TruncatedDescriptor = 6;

    /// <summary>Gets external UTF-8 test data.</summary>
    private static ReadOnlySpan<byte> ValidBytes => "abcdefghijklm"u8;

    /// <summary>Rejects malformed descriptors for binary and text views.</summary>
    /// <param name="kind">Arrow discriminator.</param>
    /// <param name="damage">Descriptor mutation.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(BinaryView, InvalidIndex)]
    [Arguments(BinaryView, NegativeIndex)]
    [Arguments(BinaryView, NegativeOffset)]
    [Arguments(BinaryView, InvalidOffset)]
    [Arguments(BinaryView, NegativeLength)]
    [Arguments(BinaryView, InvalidPrefix)]
    [Arguments(BinaryView, TruncatedDescriptor)]
    [Arguments(Utf8View, InvalidIndex)]
    [Arguments(Utf8View, NegativeIndex)]
    [Arguments(Utf8View, NegativeOffset)]
    [Arguments(Utf8View, InvalidOffset)]
    [Arguments(Utf8View, NegativeLength)]
    [Arguments(Utf8View, InvalidPrefix)]
    [Arguments(Utf8View, TruncatedDescriptor)]
    public async Task RejectsMalformedDescriptors(byte kind, int damage)
    {
        var data = ValidBytes.ToArray();
        var descriptor = ExternalDescriptor(data);
        switch (damage)
        {
            case InvalidIndex:
                {
                    BinaryPrimitives.WriteInt32LittleEndian(descriptor.AsSpan(IndexPosition), 1);
                    break;
                }

            case NegativeIndex:
                {
                    BinaryPrimitives.WriteInt32LittleEndian(descriptor.AsSpan(IndexPosition), -1);
                    break;
                }

            case NegativeOffset:
                {
                    BinaryPrimitives.WriteInt32LittleEndian(descriptor.AsSpan(OffsetPosition), -1);
                    break;
                }

            case InvalidOffset:
                {
                    BinaryPrimitives.WriteInt32LittleEndian(descriptor.AsSpan(OffsetPosition), 1);
                    break;
                }

            case NegativeLength:
                {
                    BinaryPrimitives.WriteInt32LittleEndian(descriptor, -1);
                    break;
                }

            case InvalidPrefix:
                {
                    descriptor[PrefixSize] ^= 1;
                    break;
                }

            case TruncatedDescriptor:
                {
                    Array.Resize(ref descriptor, DescriptorSize - 1);
                    break;
                }
        }

        await RejectAsync(CreateStream(kind, descriptor, data));
    }

    /// <summary>Rejects invalid UTF-8 in inline and external text payloads.</summary>
    /// <param name="external">Whether the value uses an external buffer.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task RejectsMalformedUtf8(bool external)
    {
        var data = ValidBytes.ToArray();
        data[0] = 0xFF;
        var descriptor = external ? ExternalDescriptor(data) : new byte[DescriptorSize];
        if (!external)
        {
            BinaryPrimitives.WriteInt32LittleEndian(descriptor, 1);
            descriptor[PrefixSize] = 0xFF;
        }

        await RejectAsync(CreateStream(Utf8View, descriptor, external ? data : []));
    }

    /// <summary>Confirms the fixture layout decodes a valid external value.</summary>
    /// <param name="kind">Arrow discriminator.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(BinaryView)]
    [Arguments(Utf8View)]
    public async Task ReadsValidFixture(byte kind)
    {
        var data = ValidBytes.ToArray();
        await using var input = new MemoryStream(CreateStream(kind, ExternalDescriptor(data), data));
        var batch = await ArrowIpc.ReadBatchesAsync(input, CancellationToken.None).SingleAsync();
        if (kind == BinaryView)
        {
            await Assert.That(((byte[])batch.GetValue(0, 0)!).SequenceEqual(data)).IsTrue();
        }
        else
        {
            await Assert.That(batch.GetValue(0, 0)).IsEqualTo(ValidText);
        }
    }

    /// <summary>Creates an external descriptor referencing the first data buffer.</summary>
    /// <param name="data">External value bytes.</param>
    /// <returns>The descriptor.</returns>
    private static byte[] ExternalDescriptor(byte[] data)
    {
        var descriptor = new byte[DescriptorSize];
        BinaryPrimitives.WriteInt32LittleEndian(descriptor, data.Length);
        data.AsSpan(0, PrefixSize).CopyTo(descriptor.AsSpan(PrefixSize));
        return descriptor;
    }

    /// <summary>Builds a one-row IPC stream independently of the production writer.</summary>
    /// <param name="kind">Arrow discriminator.</param>
    /// <param name="descriptor">Physical view descriptor.</param>
    /// <param name="data">Variadic data buffer.</param>
    /// <returns>The stream bytes.</returns>
    private static byte[] CreateStream(byte kind, byte[] descriptor, byte[] data)
    {
        var body = new byte[DescriptorSize + data.Length];
        descriptor.CopyTo(body, 0);
        data.CopyTo(body, DescriptorSize);
        var batch = Batch(1, [1, 0], [0, 0, 0, descriptor.Length, DescriptorSize, data.Length]);
        batch[VariadicCountsSlot] = new ReadOnlyMemory<long>([1]);
        return [.. SchemaFrame(Field("v", kind, true)), .. BatchFrame(batch, body)];
    }

    /// <summary>Checks that decoding the fixture produces a format error.</summary>
    /// <param name="bytes">Encoded malformed stream.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task RejectAsync(byte[] bytes)
    {
        await using var input = new MemoryStream(bytes);
        await using var batches = ArrowIpc.ReadBatchesAsync(input, CancellationToken.None).GetAsyncEnumerator();
        await Assert.That(async () => await batches.MoveNextAsync()).Throws<FormatException>();
    }
}
