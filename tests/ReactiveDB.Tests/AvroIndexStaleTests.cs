// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks stale container detection after indexed discovery.</summary>
public sealed class AvroIndexStaleTests
{
    /// <summary>Truncated file mutation.</summary>
    private const int Shorter = 0;

    /// <summary>Extended file mutation.</summary>
    private const int Longer = 1;

    /// <summary>Header synchronization marker mutation.</summary>
    private const int HeaderSync = 2;

    /// <summary>Selected block count mutation.</summary>
    private const int Count = 3;

    /// <summary>Selected block payload-length mutation.</summary>
    private const int Length = 4;

    /// <summary>Selected block trailing synchronization marker mutation.</summary>
    private const int BlockSync = 5;

    /// <summary>Selected middle block.</summary>
    private const int BlockIndex = 1;

    /// <summary>Synchronization marker length.</summary>
    private const int SyncLength = 16;

    /// <summary>One-byte count and one-byte payload size for the selected fixture block.</summary>
    private const long FramingBytes = 2;

    /// <summary>Mask changing a small positive Avro long to another positive value.</summary>
    private const byte ChangePositive = 2;

    /// <summary>Rejects changed length or indexed framing in block and range reads.</summary>
    /// <param name="mutation">Container field to change after discovery.</param>
    /// <param name="range">Whether to read a record range instead of one block.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(Shorter, false)]
    [Arguments(Shorter, true)]
    [Arguments(Longer, false)]
    [Arguments(Longer, true)]
    [Arguments(HeaderSync, false)]
    [Arguments(HeaderSync, true)]
    [Arguments(Count, false)]
    [Arguments(Count, true)]
    [Arguments(Length, false)]
    [Arguments(Length, true)]
    [Arguments(BlockSync, false)]
    [Arguments(BlockSync, true)]
    public async Task MutatedContainerIsRejected(int mutation, bool range)
    {
        await using var original = await AvroIndexFixture.OpenAsync();
        var index = await AvroFile.ReadIndexAsync(original, CancellationToken.None);
        var first = index.Blocks[0];
        var selected = index.Blocks[BlockIndex];
        await Assert.That(selected.PayloadOffset - selected.Offset).IsEqualTo(FramingBytes);
        await using var changed = new MemoryStream();
        changed.Write(original.ToArray());
        Mutate(changed, mutation, first, selected);

        if (range)
        {
            await Assert.That(async () => await AvroFile.ReadRangeAsync(changed, index, selected.FirstRecord, 1, CancellationToken.None).ToArrayAsync())
                .Throws<InvalidDataException>();
        }
        else
        {
            await Assert.That(async () => await AvroFile.ReadBlockAsync(changed, index, BlockIndex, CancellationToken.None).ToArrayAsync())
                .Throws<InvalidDataException>();
        }

        await Assert.That(changed.CanRead).IsTrue();
    }

    /// <summary>Alters one indexed boundary.</summary>
    /// <param name="changed">Writable copy.</param>
    /// <param name="mutation">Selected change.</param>
    /// <param name="first">Initial block.</param>
    /// <param name="selected">Target block.</param>
    private static void Mutate(MemoryStream changed, int mutation, in AvroBlock first, in AvroBlock selected)
    {
        switch (mutation)
        {
            case Shorter:
            {
                changed.SetLength(changed.Length - 1);
                break;
            }

            case Longer:
            {
                changed.Position = changed.Length;
                changed.WriteByte(0);
                break;
            }

            case HeaderSync:
            {
                Flip(changed, first.Offset - SyncLength, 1);
                break;
            }

            case Count:
            {
                Flip(changed, selected.Offset, ChangePositive);
                break;
            }

            case Length:
            {
                Flip(changed, selected.PayloadOffset - 1, ChangePositive);
                break;
            }

            case BlockSync:
            {
                Flip(changed, selected.PayloadOffset + selected.PayloadLength, 1);
                break;
            }
        }
    }

    /// <summary>Changes a single byte without altering the stream length.</summary>
    /// <param name="stream">Writable container copy.</param>
    /// <param name="offset">Byte offset.</param>
    /// <param name="mask">Bits to toggle.</param>
    private static void Flip(MemoryStream stream, long offset, byte mask)
    {
        stream.Position = offset;
        var value = stream.ReadByte();
        stream.Position = offset;
        stream.WriteByte((byte)(value ^ mask));
    }
}
