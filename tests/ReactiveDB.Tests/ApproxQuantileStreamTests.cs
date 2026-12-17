// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks approximate quantiles of numeric streams.</summary>
public sealed class ApproxQuantileStreamTests
{
    /// <summary>Median probability.</summary>
    private const double Median = 0.5;

    /// <summary>Largest observation.</summary>
    private const double Maximum = 9D;

    /// <summary>Repeated observation.</summary>
    private const double Repeated = 4D;

    /// <summary>Only finite observation.</summary>
    private const double Finite = 7D;

    /// <summary>Endpoints retain exact finite minimum and maximum.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Endpoints()
    {
        int[] values = [9, 1, 4];
        await Assert.That(await values.ToAsyncEnumerable().ApproxQuantileAsync(0, CancellationToken.None)).IsEqualTo(1D);
        await Assert.That(await values.ToAsyncEnumerable().ApproxQuantileAsync(1, CancellationToken.None)).IsEqualTo(Maximum);
        decimal[] repeated = [4M, 4M, 4M];
        await Assert.That(await repeated.ToAsyncEnumerable().ApproxQuantileAsync(Median, CancellationToken.None)).IsEqualTo(Repeated);
    }

    /// <summary>Empty and entirely nonfinite inputs produce null.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FiniteObservations()
    {
        await Assert.That(await AsyncEnumerable.Empty<int>().ApproxQuantileAsync(Median, CancellationToken.None)).IsNull();
        double[] invalid = [double.NaN, double.PositiveInfinity, double.NegativeInfinity];
        await Assert.That(await invalid.ToAsyncEnumerable().ApproxQuantileAsync(Median, CancellationToken.None)).IsNull();
        double[] mixed = [double.NaN, 7, double.PositiveInfinity];
        await Assert.That(await mixed.ToAsyncEnumerable().ApproxQuantileAsync(Median, CancellationToken.None)).IsEqualTo(Finite);
    }

    /// <summary>Invalid probabilities fail even for empty input.</summary>
    /// <param name="fraction">Invalid probability.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(-0.1)]
    [Arguments(1.1)]
    [Arguments(double.NaN)]
    [Arguments(double.PositiveInfinity)]
    [Arguments(double.NegativeInfinity)]
    public async Task InvalidFraction(double fraction) =>
        await Assert.That(async () => await AsyncEnumerable.Empty<int>().ApproxQuantileAsync(fraction, CancellationToken.None)).Throws<ArgumentOutOfRangeException>();

    /// <summary>Null sources and cancellation are validated.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Validation()
    {
        IAsyncEnumerable<int> source = null!;
        await Assert.That(async () => await source.ApproxQuantileAsync(Median, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(static async () => await AsyncEnumerable.Empty<int>().ApproxQuantileAsync(Median, new(true))).Throws<OperationCanceledException>();
    }
}
