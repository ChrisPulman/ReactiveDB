// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks peer group boundary indexing for window frames.</summary>
public sealed class WindowPeerIndexTests
{
    /// <summary>Start of the second peer group.</summary>
    private const int SecondGroup = 2;

    /// <summary>Third input row.</summary>
    private const int ThirdRow = 3;

    /// <summary>Start of the second partition.</summary>
    private const int SecondPartition = 4;

    /// <summary>Start of the last peer group.</summary>
    private const int LastGroup = 6;

    /// <summary>Exclusive end of the input.</summary>
    private const int InputEnd = 7;

    /// <summary>Resolves group edges and clips displacements to each partition.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task BoundariesRespectPeerGroupsAndPartitions()
    {
        int[] keys = [1, 2, 1, 2, 3, 3, 4];
        int[] indices = [2, 0, 3, 1, 4, 5, 6];
        var index = new SqlWindowPeerIndex(indices, (left, right) => keys[left].CompareTo(keys[right]), CancellationToken.None);

        await Assert.That(index.Boundary(SecondGroup, 0, SecondPartition, 0, false)).IsEqualTo(SecondGroup);
        await Assert.That(index.Boundary(SecondGroup, 0, SecondPartition, 0, true)).IsEqualTo(SecondPartition);
        await Assert.That(index.Boundary(SecondGroup, 0, SecondPartition, -1, false)).IsEqualTo(0);
        await Assert.That(index.Boundary(SecondGroup, 0, SecondPartition, -1, true)).IsEqualTo(SecondGroup);
        await Assert.That(index.Boundary(SecondGroup, 0, SecondPartition, 1, false)).IsEqualTo(SecondPartition);
        await Assert.That(index.Boundary(SecondGroup, 0, SecondPartition, long.MinValue, true)).IsEqualTo(0);
        await Assert.That(index.Boundary(SecondGroup, 0, SecondPartition, long.MaxValue, true)).IsEqualTo(SecondPartition);
        await Assert.That(index.Boundary(SecondPartition, SecondPartition, InputEnd, 1, false)).IsEqualTo(LastGroup);
        await Assert.That(index.Boundary(SecondPartition, SecondPartition, InputEnd, 1, true)).IsEqualTo(InputEnd);
        await Assert.That(index.Boundary(SecondPartition, SecondPartition, InputEnd, -1, true)).IsEqualTo(SecondPartition);
        await Assert.That(index.Boundary(LastGroup, SecondPartition, InputEnd, 1, false)).IsEqualTo(InputEnd);
    }

    /// <summary>Returns the partition boundary for empty input and empty partitions.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EmptyPartitionReturnsItsBoundary()
    {
        var empty = new SqlWindowPeerIndex([], static (left, right) => left.CompareTo(right), CancellationToken.None);
        await Assert.That(empty.Boundary(0, 0, 0, long.MaxValue, true)).IsEqualTo(0);

        var index = new SqlWindowPeerIndex([1, SecondGroup], static (left, right) => left.CompareTo(right), CancellationToken.None);
        await Assert.That(index.Boundary(SecondGroup, SecondGroup, SecondGroup, long.MinValue, false)).IsEqualTo(SecondGroup);
    }

    /// <summary>Observes cancellation before scanning, even when input is empty.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ConstructionHonorsPreCanceledToken()
    {
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        await Assert.That(() => new SqlWindowPeerIndex([], static (left, right) => left.CompareTo(right), cancellation.Token)).Throws<OperationCanceledException>();
    }

    /// <summary>Observes cancellation raised while comparing adjacent rows.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ConstructionHonorsCancellationDuringScan()
    {
        using var cancellation = new CancellationTokenSource();
        var cancellationTask = Task.CompletedTask;
        int CompareAndCancel(int left, int right)
        {
            cancellationTask = cancellation.CancelAsync();
            return left.CompareTo(right);
        }

        await Assert.That(() => new SqlWindowPeerIndex([1, SecondGroup, ThirdRow], CompareAndCancel, cancellation.Token)).Throws<OperationCanceledException>();
        await cancellationTask;
    }
}
