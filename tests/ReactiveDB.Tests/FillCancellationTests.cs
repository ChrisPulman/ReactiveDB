// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks cancellation while preparing and reading fill partitions.</summary>
public sealed class FillCancellationTests
{
    /// <summary>Stops evaluating partition inputs when cancellation occurs during preparation.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Prepare_CanceledDuringInputReads_StopsBeforeEnd()
    {
        const int cancelAfter = 3;
        const int rowCount = 8;
        using var cancellation = new CancellationTokenSource();
        var rows = new List<int>(rowCount);
        for (var i = 0; i < rowCount; i++)
        {
            rows.Add(i);
        }

        var reads = 0;
        var keys = 0;
        var index = new SqlFillIndex<int>(
            row =>
            {
                reads++;
                if (reads == cancelAfter)
                {
                    cancellation.Cancel();
                }

                return row;
            },
            row =>
            {
                keys++;
                return row;
            },
            cancellation.Token);
        var frame = new SqlWindowCall<int>.Frame(rows, rows.ToArray(), 0, rowCount, 0, rowCount, 0, 1, 0, rowCount, default);

        await Assert.That(() => index.Evaluate(frame)).Throws<OperationCanceledException>();
        await Assert.That(reads).IsEqualTo(cancelAfter);
        await Assert.That(keys).IsEqualTo(cancelAfter);
        await Assert.That(reads).IsLessThan(rowCount);
    }

    /// <summary>Rejects cached original and interpolated samples after cancellation.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Evaluate_CanceledAfterPreparation_RejectsCachedReads()
    {
        const int last = 2;
        const int rowCount = 3;
        using var cancellation = new CancellationTokenSource();
        List<(int X, object? Y)> rows = [(0, 0), (1, null), (last, last)];
        var reads = 0;
        var keys = 0;
        var index = new SqlFillIndex<(int X, object? Y)>(
            row =>
            {
                reads++;
                return row.Y;
            },
            row =>
            {
                keys++;
                return row.X;
            },
            cancellation.Token);
        var missing = new SqlWindowCall<(int X, object? Y)>.Frame(rows, [0, 1, last], 0, rowCount, 0, rowCount, 1, 1, 0, rowCount, default);
        await Assert.That(index.Evaluate(missing)).IsEqualTo(1);
        await Assert.That(reads).IsEqualTo(rowCount);
        await Assert.That(keys).IsEqualTo(rowCount);

        await cancellation.CancelAsync();
        var original = missing with { Position = 0 };
        await Assert.That(() => index.Evaluate(original)).Throws<OperationCanceledException>();
        await Assert.That(() => index.Evaluate(missing)).Throws<OperationCanceledException>();
        await Assert.That(reads).IsEqualTo(rowCount);
        await Assert.That(keys).IsEqualTo(rowCount);
    }
}
