// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies cached secondary ordering within window partitions.</summary>
public sealed class SqlWindowSecondaryTests
{
    /// <summary>First excluded row value.</summary>
    private const int OutsideFirst = 99;

    /// <summary>Largest partition key.</summary>
    private const int HighKey = 30;

    /// <summary>Smallest partition key.</summary>
    private const int LowKey = 10;

    /// <summary>Middle partition key.</summary>
    private const int MiddleKey = 20;

    /// <summary>Last excluded row value.</summary>
    private const int OutsideLast = 88;

    /// <summary>Second zero-based position.</summary>
    private const int SecondPosition = 2;

    /// <summary>Number of partition rows.</summary>
    private const int PartitionLength = 3;

    /// <summary>Exclusive offset partition boundary.</summary>
    private const int PartitionEnd = 4;

    /// <summary>Checks partition-relative positions and one read per row and term.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task SortReturnsRelativePositionsAndCachesKeys()
    {
        var firstReads = 0;
        var secondReads = 0;
        List<int> rows = [OutsideFirst, HighKey, LowKey, MiddleKey, OutsideLast];
        int[] order = [0, PartitionLength, 1, SecondPosition, PartitionEnd];
        var frame = new SqlWindowCall<int>.Frame(rows, order, 1, PartitionEnd, 1, PartitionEnd, 1, 1, 1, PartitionEnd, default);
        SqlOrderedValues<int>.Term[] terms =
        [
            new(new("first", false, false), row =>
            {
                firstReads++;
                return row;
            }),
            new(new("second", true, false), row =>
            {
                secondReads++;
                return row;
            }),
        ];

        var result = SqlWindowSecondary<int>.Sort(frame, terms, CancellationToken.None);

        await Assert.That(string.Join(",", result)).IsEqualTo("2,0,1");
        await Assert.That(firstReads).IsEqualTo(PartitionLength);
        await Assert.That(secondReads).IsEqualTo(PartitionLength);
    }

    /// <summary>Checks that equal keys retain their partition positions.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task EqualKeysRetainPartitionOrder()
    {
        var frame = new SqlWindowCall<int>.Frame([PartitionLength, 1, SecondPosition], [SecondPosition, 0, 1], 0, PartitionLength, 0, PartitionLength, 0, 1, 0, PartitionLength, default);
        SqlOrderedValues<int>.Term[] terms = [new(new("key", false, false), static _ => 1)];

        var result = SqlWindowSecondary<int>.Sort(frame, terms, CancellationToken.None);

        await Assert.That(string.Join(",", result)).IsEqualTo("0,1,2");
    }

    /// <summary>Checks cancellation before key readers execute.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task CanceledSortDoesNotReadKeys()
    {
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        var reads = 0;
        var frame = new SqlWindowCall<int>.Frame([1], [0], 0, 1, 0, 1, 0, 1, 0, 1, default);
        SqlOrderedValues<int>.Term[] terms = [new(new("key", false, false), row =>
        {
            reads++;
            return row;
        })];

        await Assert.That(() => SqlWindowSecondary<int>.Sort(frame, terms, cancellation.Token)).Throws<OperationCanceledException>();
        await Assert.That(reads).IsEqualTo(0);
    }
}
