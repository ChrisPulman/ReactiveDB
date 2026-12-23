// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks the shape and descriptor ownership of integer set batches.</summary>
public sealed class IntegerSetBatchTests
{
    /// <summary>The first column index.</summary>
    private const int FirstColumn = 0;

    /// <summary>The second column index.</summary>
    private const int SecondColumn = 1;

    /// <summary>The number of columns in the two-column cases.</summary>
    private const int TwoColumns = 2;

    /// <summary>The number of logical rows in the selected-column case.</summary>
    private const int SelectedRows = 2;

    /// <summary>The index of the third physical value.</summary>
    private const int ThirdPhysicalIndex = 2;

    /// <summary>The length of the larger physical column.</summary>
    private const int ThreePhysicalValuesCount = 3;

    /// <summary>A value used to distinguish borrowed backing storage.</summary>
    private const int UpdatedValue = 42;

    /// <summary>A physical column with one value.</summary>
    private static readonly int[] OnePhysicalValue = new int[1];

    /// <summary>A physical column with two values.</summary>
    private static readonly int[] TwoPhysicalValues = new int[TwoColumns];

    /// <summary>A physical column with three values.</summary>
    private static readonly int[] ThreePhysicalValues = new int[ThreePhysicalValuesCount];

    /// <summary>A selection containing one logical row.</summary>
    private static readonly int[] OneSelection = [FirstColumn];

    /// <summary>A selection containing two logical rows in reverse order.</summary>
    private static readonly int[] TwoSelections = [ThirdPhysicalIndex, FirstColumn];

    /// <summary>Rejects a batch without columns.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ConstructorRejectsNoColumns() =>
        await Assert.That(static () => new IntegerSetBatch()).Throws<ArgumentException>();

    /// <summary>Rejects columns whose logical row counts differ.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ConstructorRejectsDifferentLogicalLengths()
    {
        var first = new IntegerBatch(TwoPhysicalValues, null, OneSelection);
        var second = new IntegerBatch(TwoPhysicalValues, null, null);

        await Assert.That(() => new IntegerSetBatch(first, second)).Throws<ArgumentException>();
    }

    /// <summary>Accepts different physical lengths when selections have equal logical lengths.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ConstructorUsesLogicalLengths()
    {
        var first = new IntegerBatch(ThreePhysicalValues, null, TwoSelections);
        var second = new IntegerBatch(TwoPhysicalValues, null, null);
        var batch = new IntegerSetBatch(first, second);

        await Assert.That(batch.Count).IsEqualTo(SelectedRows);
        await Assert.That(batch.ColumnCount).IsEqualTo(TwoColumns);
        await Assert.That(batch[FirstColumn]).IsEqualTo(first);
        await Assert.That(batch[SecondColumn]).IsEqualTo(second);
    }

    /// <summary>Accepts empty logical columns even when their physical lengths differ.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ConstructorAcceptsEmptyLogicalColumns()
    {
        var selectedEmpty = new IntegerBatch(OnePhysicalValue, null, ReadOnlyMemory<int>.Empty);
        var empty = default(IntegerBatch);
        var batch = new IntegerSetBatch(selectedEmpty, empty);

        await Assert.That(batch.Count).IsEqualTo(0);
        await Assert.That(batch.ColumnCount).IsEqualTo(TwoColumns);
        await Assert.That(batch[FirstColumn]).IsEqualTo(selectedEmpty);
        await Assert.That(batch[SecondColumn]).IsEqualTo(empty);
    }

    /// <summary>Copies descriptors while continuing to borrow their backing values.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ConstructorCopiesDescriptors()
    {
        var values = new[] { 1 };
        var original = new IntegerBatch(values, null, null);
        var columns = new[] { original };
        var batch = new IntegerSetBatch(columns);

        columns[FirstColumn] = default;
        values[FirstColumn] = UpdatedValue;

        await Assert.That(batch.ColumnCount).IsEqualTo(1);
        await Assert.That(batch.Count).IsEqualTo(1);
        await Assert.That(batch[FirstColumn]).IsEqualTo(original);
        await Assert.That(batch[FirstColumn].Values.Span[FirstColumn]).IsEqualTo(UpdatedValue);
    }

    /// <summary>Rejects negative indices and indices at the column count.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task IndexerRejectsInvalidIndices()
    {
        var batch = new IntegerSetBatch(default(IntegerBatch));

        await Assert.That(() => batch[-1]).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => batch[batch.ColumnCount]).Throws<ArgumentOutOfRangeException>();
    }
}
