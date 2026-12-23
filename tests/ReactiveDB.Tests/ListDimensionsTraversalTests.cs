// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;

namespace ReactiveDB.Tests;

/// <summary>Checks traversal, rank and cancellation of nested list dimensions.</summary>
public sealed class ListDimensionsTraversalTests
{
    /// <summary>Maximum supported nesting depth.</summary>
    private const int MaximumDepth = 256;

    /// <summary>Second axis and expected matrix rank.</summary>
    private const int Second = 2;

    /// <summary>Column count.</summary>
    private const int Columns = 3;

    /// <summary>Reads the common length of each axis in a rectangular list.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PositionsReadsNestedAxes()
    {
        object?[] source = [new object?[Columns], new object?[Columns]];
        await Assert.That(SqlListDimensions.Positions(source, 1, CancellationToken.None)).IsEqualTo(Second);
        await Assert.That(SqlListDimensions.Positions(source, Second, CancellationToken.None)).IsEqualTo(Columns);
        await Assert.That(SqlListDimensions.Rank(source)).IsEqualTo(Second);
    }

    /// <summary>Byte arrays are scalar leaves, while mixed list and scalar levels have no rank.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RankTreatsBlobsAsLeavesAndRejectsMixedLevels()
    {
        object?[] blobs = [new byte[] { 1, 0 }, new byte[] { 1 }];
        object?[] nestedBlobs = [new object?[] { new byte[] { 1 } }, new object?[] { new byte[] { 0 } }];
        object?[] mixed = [new object?[] { 1 }, 2];
        await Assert.That(SqlListDimensions.Rank(blobs)).IsEqualTo(1);
        await Assert.That(SqlListDimensions.Rank(nestedBlobs)).IsEqualTo(Second);
        await Assert.That(SqlListDimensions.Rank(mixed)).IsNull();
    }

    /// <summary>The depth limit accepts 256 lists and rejects another enclosing list.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RankEnforcesDepthLimit()
    {
        object? value = 1;
        for (var depth = 0; depth < MaximumDepth; depth++)
        {
            value = new object?[] { value };
        }

        var maximum = (IList)value;
        await Assert.That(SqlListDimensions.Rank(maximum)).IsEqualTo(MaximumDepth);
        IList tooDeep = new object?[] { maximum };
        await Assert.That(() => SqlListDimensions.Rank(tooDeep)).Throws<FormatException>();
    }

    /// <summary>Cancellation occurring as a nested child is retrieved interrupts traversal.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PositionsObservesCancellationDuringTraversal()
    {
        using var cancellation = new CancellationTokenSource();
        IList source = new CancelOnReadList(cancellation, [new object?[] { 1 }, new object?[] { 0 }]);
        await Assert.That(() => SqlListDimensions.Positions(source, Second, cancellation.Token)).Throws<OperationCanceledException>();
        await Assert.That(cancellation.IsCancellationRequested).IsTrue();
    }

    /// <summary>A read-only list that cancels during its first indexed read.</summary>
    /// <param name="cancellation">Signal to cancel at first read.</param>
    /// <param name="items">Contents.</param>
    private sealed class CancelOnReadList(CancellationTokenSource cancellation, object?[] items) : IList
    {
        /// <inheritdoc/>
        public int Count => items.Length;

        /// <inheritdoc/>
        public bool IsReadOnly => true;

        /// <inheritdoc/>
        public bool IsFixedSize => true;

        /// <inheritdoc/>
        public bool IsSynchronized => false;

        /// <inheritdoc/>
        public object SyncRoot => items;

        /// <inheritdoc/>
        public object? this[int index]
        {
            get
            {
                cancellation.Cancel();
                return items[index];
            }

            set => throw new NotSupportedException();
        }

        /// <inheritdoc/>
        public int Add(object? value) => throw new NotSupportedException();

        /// <inheritdoc/>
        public void Clear() => throw new NotSupportedException();

        /// <inheritdoc/>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        public bool Contains(object? value) => ((IList)items).Contains(value);

        /// <inheritdoc/>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        public int IndexOf(object? value) => ((IList)items).IndexOf(value);

        /// <inheritdoc/>
        public void Insert(int index, object? value) => throw new NotSupportedException();

        /// <inheritdoc/>
        public void Remove(object? value) => throw new NotSupportedException();

        /// <inheritdoc/>
        public void RemoveAt(int index) => throw new NotSupportedException();

        /// <inheritdoc/>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        public void CopyTo(Array array, int index) => items.CopyTo(array, index);

        /// <inheritdoc/>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        public IEnumerator GetEnumerator() => items.GetEnumerator();
    }
}
