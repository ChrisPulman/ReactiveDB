// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks exact merge identity, associativity and count boundaries.</summary>
public sealed class IntegerStatisticsMergeTests
{
    /// <summary>Expected input count.</summary>
    private const long Count = 6;

    /// <summary>Slope of the fixture relation.</summary>
    private const double Slope = 2;

    /// <summary>Intercept of the fixture relation.</summary>
    private const double Intercept = 3;

    /// <summary>Allowed rounding error for derived regression values.</summary>
    private const double Tolerance = 1e-12;

    /// <summary>Moments are independent of merge association and asynchronous partitioning.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MomentsMergeAndPartitionInvariant()
    {
        int[] first = [1, 2];
        int[] second = [-4, 3];
        int[] third = [5, 9];
        var a = Batch(first).MeasureIntegers(CancellationToken.None);
        var b = Batch(second).MeasureIntegers(CancellationToken.None);
        var c = Batch(third).MeasureIntegers(CancellationToken.None);
        var whole = Batch([.. first, .. second, .. third]).MeasureIntegers(CancellationToken.None);
        IntegerMoments empty = default;
        await Assert.That(empty.Merge(whole)).IsEqualTo(whole);
        await Assert.That(whole.Merge(empty)).IsEqualTo(whole);
        await Assert.That(a.Merge(b).Merge(c)).IsEqualTo(whole);
        await Assert.That(a.Merge(b.Merge(c))).IsEqualTo(whole);
        ReadOnlyMemory<int>[] partitions = [first, ReadOnlyMemory<int>.Empty, second, third];
        var streamed = await partitions.ToAsyncEnumerable().MeasureIntegersAsync(CancellationToken.None);
        await Assert.That(streamed).IsEqualTo(whole);
        await Assert.That(whole.Count).IsEqualTo(Count);
    }

    /// <summary>Regression merges preserve exact paired totals and derived values across partitions.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RegressionMergeAndPartitionInvariant()
    {
        int[] firstX = [1, 2];
        int[] secondX = [-4, 3];
        int[] thirdX = [5, 9];
        int[] firstY = [5, 7];
        int[] secondY = [-5, 9];
        int[] thirdY = [13, 21];
        var x1 = Batch(firstX);
        var x2 = Batch(secondX);
        var x3 = Batch(thirdX);
        var y1 = Batch(firstY);
        var y2 = Batch(secondY);
        var y3 = Batch(thirdY);
        var a = x1.RegressIntegers(y1, CancellationToken.None);
        var b = x2.RegressIntegers(y2, CancellationToken.None);
        var c = x3.RegressIntegers(y3, CancellationToken.None);
        var whole = Batch([.. firstX, .. secondX, .. thirdX]).RegressIntegers(
            Batch([.. firstY, .. secondY, .. thirdY]),
            CancellationToken.None);
        IntegerRegression empty = default;
        await Assert.That(empty.Merge(whole)).IsEqualTo(whole);
        await Assert.That(whole.Merge(empty)).IsEqualTo(whole);
        await Assert.That(a.Merge(b).Merge(c)).IsEqualTo(whole);
        await Assert.That(a.Merge(b.Merge(c))).IsEqualTo(whole);
        (IntegerBatch X, IntegerBatch Y)[] partitions = [(x1, y1), (default, default), (x2, y2), (x3, y3)];
        var streamed = await partitions.ToAsyncEnumerable().RegressIntegersAsync(CancellationToken.None);
        await Assert.That(streamed).IsEqualTo(whole);
        await Assert.That(whole.Count).IsEqualTo(Count);
        await Assert.That(whole.Slope).IsNotNull();
        await Assert.That(whole.Intercept).IsNotNull();
        await Assert.That(Math.Abs(whole.Slope!.Value - Slope) < Tolerance).IsTrue();
        await Assert.That(Math.Abs(whole.Intercept!.Value - Intercept) < Tolerance).IsTrue();
    }

    /// <summary>Combines near-maximum counts and wide integer totals without wrapping.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MergeAtMaximumCountAndOverflow()
    {
        var nearCount = long.MaxValue - 1;
        Int128 x = int.MaxValue;
        Int128 y = int.MinValue;
        IntegerMoments nearX = new(nearCount, x * nearCount, x * x * nearCount);
        IntegerMoments nearY = new(nearCount, y * nearCount, y * y * nearCount);
        IntegerMoments oneX = new(1, x, x * x);
        IntegerMoments oneY = new(1, y, y * y);
        var full = nearX.Merge(oneX);
        await Assert.That(full.Count).IsEqualTo(long.MaxValue);
        await Assert.That(full.Sum).IsEqualTo(x * long.MaxValue);
        await Assert.That(full.SumSquares).IsEqualTo(x * x * long.MaxValue);
        await Assert.That(() => full.Merge(oneX)).Throws<OverflowException>();
        await Assert.That(() => oneX.Merge(full)).Throws<OverflowException>();

        IntegerRegression near = new(nearX, nearY, x * y * nearCount);
        IntegerRegression one = new(oneX, oneY, x * y);
        var combined = near.Merge(one);
        await Assert.That(combined.Count).IsEqualTo(long.MaxValue);
        await Assert.That(combined.X.Sum).IsEqualTo(x * long.MaxValue);
        await Assert.That(combined.Y.Sum).IsEqualTo(y * long.MaxValue);
        await Assert.That(combined.SumProducts).IsEqualTo(x * y * long.MaxValue);
        await Assert.That(() => combined.Merge(one)).Throws<OverflowException>();
        await Assert.That(() => one.Merge(combined)).Throws<OverflowException>();
    }

    /// <summary>Wraps an all-valid integer vector.</summary>
    /// <param name="values">Physical values.</param>
    /// <returns>The integer batch.</returns>
    private static IntegerBatch Batch(int[] values) => new(values, null, null);
}
