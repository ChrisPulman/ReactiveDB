// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks decoded stripe budgets for compressed ORC batch scans.</summary>
public sealed class OrcBatchCompressionTests
{
    /// <summary>ORC struct kind.</summary>
    private const int StructKind = 12;

    /// <summary>ORC integer kind.</summary>
    private const int IntegerKind = 3;

    /// <summary>Column identifier for the unselected field.</summary>
    private const int ExcludedColumn = 2;

    /// <summary>Combined decoded size of selected presence and data streams.</summary>
    private const int SelectedBytes = 4;

    /// <summary>Selected integer value.</summary>
    private const int ExpectedValue = 42;

    /// <summary>Only selected compressed streams count against the exact decoded stripe budget.</summary>
    /// <param name="codec">ORC compression codec identifier.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(1)]
    [Arguments(2)]
    [Arguments(3)]
    [Arguments(4)]
    [Arguments(5)]
    public async Task ProjectedStreams_EnforceCombinedBudget(int codec)
    {
        await using var accepted = CreateFixture(codec);
        var options = new OrcReadOptions { Columns = ["v"], MaximumDecodedStripeBytes = SelectedBytes };
        var batches = await OrcFile.ReadBatchesAsync(accepted, options, CancellationToken.None).ToArrayAsync();
        await Assert.That(batches.Length).IsEqualTo(1);
        await Assert.That(batches[0].RowCount).IsEqualTo(1);
        var values = batches[0].GetColumn(0).ToArray();
        await Assert.That(values.Length).IsEqualTo(1);
        await Assert.That(values[0]).IsEqualTo(ExpectedValue);
        await Assert.That(accepted.CanRead).IsTrue();

        await using var rejected = CreateFixture(codec);
        var tooSmall = new OrcReadOptions { Columns = ["v"], MaximumDecodedStripeBytes = SelectedBytes - 1 };
        await Assert.That(async () => await OrcFile.ReadBatchesAsync(rejected, tooSmall, CancellationToken.None).ToArrayAsync())
            .Throws<FormatException>();
        await Assert.That(rejected.CanRead).IsTrue();
    }

    /// <summary>Compressed presence and value streams preserve nulls through an offset and limit.</summary>
    /// <param name="codec">ORC compression codec identifier.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(1)]
    [Arguments(2)]
    [Arguments(3)]
    [Arguments(4)]
    [Arguments(5)]
    public async Task CompressedNullableColumn_PreservesSelectedRows(int codec)
    {
        const int longKind = 4;
        const int rowCount = 5;
        const int selectedCount = 3;
        const int decodedBytes = 6;
        await using var stream = OrcFixture.Single(longKind, rowCount, Convert.FromHexString("FD030004"), present: Convert.FromHexString("FFA8"), codec: codec);
        var options = new OrcReadOptions { Columns = ["v"], Offset = 1, Limit = selectedCount, MaximumDecodedStripeBytes = decodedBytes };
        var batches = await OrcFile.ReadBatchesAsync(stream, options, CancellationToken.None).ToArrayAsync();
        await Assert.That(batches.Length).IsEqualTo(1);
        await Assert.That(batches[0].RowCount).IsEqualTo(selectedCount);
        var values = batches[0].GetColumn(0).ToArray();
        await Assert.That(values.Length).IsEqualTo(selectedCount);
        await Assert.That(values[0]).IsNull();
        await Assert.That(values[1]).IsEqualTo(0L);
        const int last = 2;
        await Assert.That(values[last]).IsNull();
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Builds a selected presence stream, an excluded column, and selected integer data.</summary>
    /// <param name="codec">ORC compression codec identifier.</param>
    /// <returns>Readable fixture.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static MemoryStream CreateFixture(int codec) => OrcFixture.Create(
        1,
        [(StructKind, [1, ExcludedColumn], ["v", "other"]), (IntegerKind, [], []), (IntegerKind, [], [])],
        [(1, 0, [0xff, 0x80]), (ExcludedColumn, 1, [0xff, 0x56]), (1, 1, [0xff, 0x54])],
        [(0, 0), (0, 0), (0, 0)],
        codec: codec);
}
