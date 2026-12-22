// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies cancellation during ordered ranking key materialization.</summary>
public sealed class OrderedRankCancellationTests
{
    /// <summary>Number of rows in the partition.</summary>
    private const int RowCount = 3;

    /// <summary>Checks that cancellation in a secondary reader stops subsequent row reads.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task CancellationDuringSecondaryKeyReadStopsMaterialization()
    {
        const int expectedSecondaryReads = 1;
        using var cancellation = new CancellationTokenSource();
        var primaryReads = 0;
        var secondaryReads = 0;
        var frame = new SqlWindowCall<int>.Frame([1, 1, 1], [0, 1, RowCount - 1], 0, RowCount, 0, RowCount, 0, 1, 0, RowCount, default);
        SqlOrderedValues<int>.Term[] terms =
        [
            new(new("primary", false, false), row =>
            {
                primaryReads++;
                return row;
            }),
            new(new("secondary", false, false), row =>
            {
                secondaryReads++;
                cancellation.Cancel();
                return row;
            }),
        ];
        var peers = new int[RowCount];

        await Assert.That(() => SqlWindowSecondary<int>.Sort(frame, terms, peers, cancellation.Token)).Throws<OperationCanceledException>();
        await Assert.That(primaryReads).IsEqualTo(RowCount);
        await Assert.That(secondaryReads).IsEqualTo(expectedSecondaryReads);
    }

    /// <summary>Checks that cancellation by the final key reader still prevents a successful sort.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task CancellationDuringFinalKeyReadIsObserved()
    {
        using var cancellation = new CancellationTokenSource();
        var reads = 0;
        var frame = new SqlWindowCall<int>.Frame([1, 1, 1], [0, 1, RowCount - 1], 0, RowCount, 0, RowCount, 0, 1, 0, RowCount, default);
        SqlOrderedValues<int>.Term[] terms =
        [
            new(new("key", false, false), row =>
            {
                reads++;
                if (reads == RowCount)
                {
                    cancellation.Cancel();
                }

                return row;
            }),
        ];
        var peers = new int[RowCount];

        await Assert.That(() => SqlWindowSecondary<int>.Sort(frame, terms, peers, cancellation.Token)).Throws<OperationCanceledException>();
        await Assert.That(reads).IsEqualTo(RowCount);
    }
}
