// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies physical stream reads for projected ORC columns.</summary>
public sealed class OrcProjectionIoTests
{
    /// <summary>Fixture AdjacentLength.</summary>
    private const int AdjacentLength = 4;

    /// <summary>Fixture StructKind.</summary>
    private const int StructKind = 12;

    /// <summary>Fixture RowIndexKind.</summary>
    private const int RowIndexKind = 6;

    /// <summary>Fixture IntegerKind.</summary>
    private const int IntegerKind = 3;

    /// <summary>Fixture FirstDataOffset.</summary>
    private const long FirstDataOffset = 5L;

    /// <summary>Fixture IndexedBodyLength.</summary>
    private const int IndexedBodyLength = 8;

    /// <summary>Fixture BodyOffset.</summary>
    private const long BodyOffset = 3L;

    /// <summary>Fixture LastDataOffset.</summary>
    private const long LastDataOffset = 9L;

    /// <summary>Fixture PairLength.</summary>
    private const int PairLength = 2;

    /// <summary>Skips indexes and excluded payloads between selected streams.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task SkipsIndexAndExcludedColumnGap()
    {
        await using var fixture = OrcFixture.Create(
            1,
            [(StructKind, [1, PairLength, IntegerKind], ["a", "excluded", "b"]), (IntegerKind, [], []), (IntegerKind, [], []), (IntegerKind, [], [])],
            [(1, RowIndexKind, [0x11, 0x22]), (1, 1, [0xff, 0x02]), (PairLength, 1, [0xff, 0x04]), (IntegerKind, 1, [0xff, 0x06])],
            [(0, 0), (0, 0), (0, 0), (0, 0)],
            indexLength: PairLength);
        await using var stream = new CountingStream(fixture.ToArray(), IndexedBodyLength);
        var rows = await OrcFile.ReadAsync(stream, new OrcReadOptions { Columns = ["a", "b"] }, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["a"]).IsEqualTo((object)1);
        await Assert.That(rows[0]["b"]).IsEqualTo((object)IntegerKind);
        await Assert.That(stream.BodyReads.Count).IsEqualTo(PairLength);
        await Assert.That(stream.BodyReads[0]).IsEqualTo((FirstDataOffset, PairLength));
        await Assert.That(stream.BodyReads[1]).IsEqualTo((LastDataOffset, PairLength));
    }

    /// <summary>Combines physically adjacent selected payloads into one read.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task CoalescesAdjacentSelectedStreams()
    {
        await using var fixture = OrcFixture.Create(
            1,
            [(StructKind, [1, PairLength], ["a", "b"]), (IntegerKind, [], []), (IntegerKind, [], [])],
            [(1, 1, [0xff, 0x02]), (PairLength, 1, [0xff, 0x04])],
            [(0, 0), (0, 0), (0, 0)]);
        await using var stream = new CountingStream(fixture.ToArray(), AdjacentLength);
        var rows = await OrcFile.ReadAsync(stream, new OrcReadOptions { Columns = ["a", "b"] }, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["a"]).IsEqualTo((object)1);
        await Assert.That(rows[0]["b"]).IsEqualTo((object)PairLength);
        await Assert.That(stream.BodyReads.Count).IsEqualTo(1);
        await Assert.That(stream.BodyReads[0]).IsEqualTo((BodyOffset, AdjacentLength));
    }

    /// <summary>Returns empty records without reading column payloads.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task EmptyProjectionDoesNotReadData()
    {
        await using var fixture = OrcFixture.Single(IntegerKind, 1, [0xff, 0x02]);
        await using var stream = new CountingStream(fixture.ToArray(), PairLength);
        var rows = await OrcFile.ReadAsync(stream, new OrcReadOptions { Columns = [] }, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0].Count).IsEqualTo(0);
        await Assert.That(stream.BodyReads.Count).IsEqualTo(0);
    }

    /// <summary>Records reads intersecting the stripe body, including accidental oversized reads.</summary>
    /// <param name="bytes">Container bytes.</param>
    /// <param name="bodyLength">Stripe body length.</param>
    private sealed class CountingStream(byte[] bytes, int bodyLength) : MemoryStream(bytes, writable: false)
    {
        /// <summary>Gets reads intersecting the stripe body.</summary>
        internal List<(long Offset, int Length)> BodyReads { get; } = [];

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            Record(buffer.Length);
            return base.ReadAsync(buffer, cancellationToken);
        }

        /// <summary>Records a body read.</summary>
        /// <param name="length">Requested byte count.</param>
        private void Record(int length)
        {
            if (Position < IntegerKind + bodyLength && Position + length > IntegerKind)
            {
                BodyReads.Add((Position, length));
            }
        }
    }
}
