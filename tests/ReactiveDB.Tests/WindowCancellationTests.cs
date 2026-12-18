// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks cancellation after window functions finish but before outputs are published.</summary>
public sealed class WindowCancellationTests
{
    /// <summary>Rows for cancellation scenarios.</summary>
    private const long Three = 3;

    /// <summary>Expected odd row numbers.</summary>
    private static readonly long[] Odd = [1, Three, 5];

    /// <summary>Stops hidden-key output sorting at the next row.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task SortStopsReadingHiddenKeys()
    {
        using var cancellation = new CancellationTokenSource();
        var reads = 0;
        var columns = Columns(row =>
        {
            reads++;
            cancellation.Cancel();
            return row;
        });
        var projection = new SqlWindowProjection<long>(["ROW_NUMBER() OVER () AS n"], columns, string.Empty, "k", null, null);

        await Assert.ThrowsAsync<OperationCanceledException>(async () => _ = await projection.EvaluateAsync(Rows(Three), null, cancellation.Token));
        await Assert.That(reads).IsEqualTo(1);
    }

    /// <summary>Stops QUALIFY before evaluating the predicate once projection completes.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task QualifyObservesCancellation()
    {
        using var cancellation = new CancellationTokenSource();
        var columns = Columns(row =>
        {
            if (row == Three - 1)
            {
                cancellation.Cancel();
            }

            return row;
        });
        var projection = new SqlWindowProjection<long>(["ROW_NUMBER() OVER () + k AS s"], columns, "s > 0", string.Empty, null, null);

        await Assert.ThrowsAsync<OperationCanceledException>(async () => _ = await projection.EvaluateAsync(Rows(Three), null, cancellation.Token));
        await Assert.That(cancellation.IsCancellationRequested).IsTrue();
    }

    /// <summary>Keeps qualifying rows in source order when not cancelled.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task QualifyCompactsInOrder()
    {
        var projection = new SqlWindowProjection<long>(["ROW_NUMBER() OVER () AS n"], Columns(static row => row), "n % 2 = 1", string.Empty, null, null);

        var results = await projection.EvaluateAsync(Rows(Odd[^1]), null, CancellationToken.None);

        await Assert.That(results.Count).IsEqualTo(Odd.Length);
        for (var index = 0; index < Odd.Length; index++)
        {
            await Assert.That(results[index]["n"]).IsEqualTo(Odd[index]);
        }
    }

    /// <summary>Creates source bindings.</summary>
    /// <param name="key">Reader for <c>k</c>.</param>
    /// <returns>Column accessors.</returns>
    private static Dictionary<string, Func<long, object?>> Columns(Func<long, object?> key) =>
        new(StringComparer.OrdinalIgnoreCase) { ["i"] = static row => row, ["k"] = key };

    /// <summary>Yields rows without observing cancellation, so only the operator can stop.</summary>
    /// <param name="count">Row count.</param>
    /// <returns>Rows.</returns>
    private static async IAsyncEnumerable<long> Rows(long count)
    {
        for (long row = 0; row < count; row++)
        {
            await Task.CompletedTask;
            yield return row;
        }
    }
}
