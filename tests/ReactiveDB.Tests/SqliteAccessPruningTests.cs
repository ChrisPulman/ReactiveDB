// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;

namespace ReactiveDB.Tests;

/// <summary>Verifies selective reads prune unrelated table leaves.</summary>
public sealed partial class SqliteSnapshotTests
{
    /// <summary>Serial type for integer one.</summary>
    private const byte PruningIntegerOne = 9;

    /// <summary>Number of pages in the selective-read fixture.</summary>
    private const int PruningPageCount = 4;

    /// <summary>Offset of the single interior cell.</summary>
    private const int PruningCellOffset = 507;

    /// <summary>Point reads do not visit an invalid unrelated right leaf.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task PointReadPrunesUnrelatedLeaf()
    {
        await using var stream = new MemoryStream(PruningSnapshot());
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        var row = await snapshot.ReadRowAsync(SampleName, 1, CancellationToken.None);
        await Assert.That(row).IsNotNull();
        await Assert.That(row!.RowId).IsEqualTo(1L);
        await Assert.That(async () => await Collect(snapshot.ReadTableAsync(SampleName, CancellationToken.None))).Throws<InvalidDataException>();
    }

    /// <summary>A narrow inclusive range does not visit an invalid unrelated right leaf.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task NarrowRangePrunesUnrelatedLeaf()
    {
        await using var stream = new MemoryStream(PruningSnapshot());
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        var rows = await Collect(snapshot.ReadRowRangeAsync(SampleName, 1, 1, CancellationToken.None));
        await Assert.That(rows.Count).IsEqualTo(1);
        await Assert.That(rows[0].RowId).IsEqualTo(1L);
        await Assert.That(async () => await Collect(snapshot.ReadTableAsync(SampleName, CancellationToken.None))).Throws<InvalidDataException>();
    }

    /// <summary>Creates a two-child tree with a valid left leaf and invalid right leaf.</summary>
    /// <returns>The database image.</returns>
    private static byte[] PruningSnapshot()
    {
        var bytes = PhysicalSnapshot([IndexTwo, PruningIntegerOne], FixturePageBytes);
        Array.Resize(ref bytes, PruningPageCount * FixturePageBytes);
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(PageCountField), PruningPageCount);
        bytes.AsSpan(FixturePageBytes, FixturePageBytes).Clear();
        bytes[FixturePageBytes] = InteriorKind;
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(FixturePageBytes + IndexThree), 1);
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(FixturePageBytes + IndexFour + 1), PruningCellOffset);
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(FixturePageBytes + RightChildField), PruningPageCount);
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(FixturePageBytes + InteriorHeaderBytes), PruningCellOffset);
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(FixturePageBytes + PruningCellOffset), IndexThree);
        bytes[FixturePageBytes + PruningCellOffset + IndexFour] = 1;
        WriteFixtureLeaf(bytes, FixturePageBytes, IndexThree, 0, [IndexTwo, PruningIntegerOne]);
        return bytes;
    }
}
