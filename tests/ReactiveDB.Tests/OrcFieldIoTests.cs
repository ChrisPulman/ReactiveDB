// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks physical stream reads for nested ORC field paths.</summary>
public sealed class OrcFieldIoTests
{
    /// <summary>Top-level selected field name.</summary>
    private const string Device = "device";

    /// <summary>Nested struct field name.</summary>
    private const string Inner = "inner";

    /// <summary>ORC struct type.</summary>
    private const int StructKind = 12;

    /// <summary>ORC integer type.</summary>
    private const int IntKind = 3;

    /// <summary>First child column.</summary>
    private const int XColumn = 2;

    /// <summary>Nested struct column.</summary>
    private const int InnerColumn = 3;

    /// <summary>Selected nested value column.</summary>
    private const int KeepColumn = 4;

    /// <summary>Excluded nested value column.</summary>
    private const int DropColumn = 5;

    /// <summary>Excluded sibling column.</summary>
    private const int YColumn = 6;

    /// <summary>Excluded top-level column.</summary>
    private const int OtherColumn = 7;

    /// <summary>Row index stream kind.</summary>
    private const int IndexKind = 6;

    /// <summary>Length of each fixture stream.</summary>
    private const int StreamBytes = 2;

    /// <summary>Stream ordinal for the selected x value.</summary>
    private const int XSlot = 2;

    /// <summary>Stream ordinal for the excluded nested value.</summary>
    private const int DropSlot = 3;

    /// <summary>Stream ordinal for the nested struct presence.</summary>
    private const int InnerPresenceSlot = 4;

    /// <summary>Stream ordinal for the selected nested value.</summary>
    private const int KeepSlot = 5;

    /// <summary>Stream ordinal for the excluded sibling.</summary>
    private const int YSlot = 6;

    /// <summary>Stream ordinal for the excluded root field.</summary>
    private const int OtherSlot = 7;

    /// <summary>Expected x value.</summary>
    private const int XValue = 7;

    /// <summary>Expected nested value.</summary>
    private const int KeepValue = 9;

    /// <summary>Only reads selected nested values and their required ancestor presence streams.</summary>
    /// <param name="batches">Whether to use the batch reader.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task SkipsUnselectedSiblingRanges(bool batches)
    {
        await using var fixture = CreateFixture();
        await using var stream = new CountingStream(fixture.ToArray());
        var options = new OrcReadOptions { FieldPaths = [[Device, "x"], [Device, Inner, "keep"]] };
        var device = await ReadDeviceAsync(stream, options, batches);
        await Assert.That(device.Count).IsEqualTo(XColumn);
        await Assert.That(device["x"]).IsEqualTo(XValue);
        var inner = (IReadOnlyDictionary<string, object?>)device[Inner]!;
        await Assert.That(inner.Count).IsEqualTo(1);
        await Assert.That(inner["keep"]).IsEqualTo(KeepValue);

        await Assert.That(stream.ReadSlot(0)).IsFalse(); // Index.
        await Assert.That(stream.ReadSlot(1)).IsTrue(); // Device presence.
        await Assert.That(stream.ReadSlot(XSlot)).IsTrue();
        await Assert.That(stream.ReadSlot(DropSlot)).IsFalse();
        await Assert.That(stream.ReadSlot(InnerPresenceSlot)).IsTrue();
        await Assert.That(stream.ReadSlot(KeepSlot)).IsTrue();
        await Assert.That(stream.ReadSlot(YSlot)).IsFalse();
        await Assert.That(stream.ReadSlot(OtherSlot)).IsFalse();
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Reads the single selected device through either public API.</summary>
    /// <param name="stream">Input file.</param>
    /// <param name="options">Nested projection.</param>
    /// <param name="batches">Selects the batch API.</param>
    /// <returns>The selected nested structure.</returns>
    private static async Task<IReadOnlyDictionary<string, object?>> ReadDeviceAsync(Stream stream, OrcReadOptions options, bool batches)
    {
        if (batches)
        {
            var result = await OrcFile.ReadBatchesAsync(stream, options, CancellationToken.None).ToArrayAsync();
            await Assert.That(result.Length).IsEqualTo(1);
            await Assert.That(result[0].RowCount).IsEqualTo(1);
            return (IReadOnlyDictionary<string, object?>)result[0].GetColumn(0).ToArray()[0]!;
        }

        var rows = await OrcFile.ReadAsync(stream, options, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0].Count).IsEqualTo(1);
        return (IReadOnlyDictionary<string, object?>)rows[0][Device]!;
    }

    /// <summary>Creates interleaved selected and excluded streams with independent byte ranges.</summary>
    /// <returns>A one-row ORC fixture.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static MemoryStream CreateFixture() => OrcFixture.Create(
        1,
        [(StructKind, [1, OtherColumn], [Device, "other"]), (StructKind, [XColumn, InnerColumn, YColumn], ["x", Inner, "y"]),
            (IntKind, [], []), (StructKind, [KeepColumn, DropColumn], ["keep", "drop"]), (IntKind, [], []), (IntKind, [], []), (IntKind, [], []), (IntKind, [], [])],
        [(1, IndexKind, [0x11, 0x22]), (1, 0, [0xff, 0x80]), (XColumn, 1, [0xff, 0x0e]), (DropColumn, 1, [0xff, 0x02]),
            (InnerColumn, 0, [0xff, 0x80]), (KeepColumn, 1, [0xff, 0x12]), (YColumn, 1, [0xff, 0x04]), (OtherColumn, 1, [0xff, 0x06])],
        [(0, 0), (0, 0), (0, 0), (0, 0), (0, 0), (0, 0), (0, 0), (0, 0)],
        indexLength: StreamBytes);

    /// <summary>Records requested reads that intersect the stripe body.</summary>
    /// <param name="bytes">Complete ORC file.</param>
    private sealed class CountingStream(byte[] bytes) : MemoryStream(bytes, writable: false)
    {
        /// <summary>Offset of the stripe body after the ORC header.</summary>
        private const long BodyOffset = 3;

        /// <summary>Number of streams in the stripe body.</summary>
        private const int StreamCount = 8;

        /// <summary>Requested byte ranges.</summary>
        private readonly List<(long Start, long End)> _reads = [];

        /// <inheritdoc/>
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            var end = Position + buffer.Length;
            if (Position < BodyOffset + (StreamCount * StreamBytes) && end > BodyOffset)
            {
                _reads.Add((Position, end));
            }

            return base.ReadAsync(buffer, cancellationToken);
        }

        /// <summary>Checks whether a body stream overlaps any requested read.</summary>
        /// <param name="slot">Stream ordinal in the fixture body.</param>
        /// <returns>Whether the stream was read.</returns>
        internal bool ReadSlot(int slot)
        {
            var start = BodyOffset + (slot * StreamBytes);
            var end = start + StreamBytes;
            foreach (var read in _reads)
            {
                if (read.Start < end && read.End > start)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
