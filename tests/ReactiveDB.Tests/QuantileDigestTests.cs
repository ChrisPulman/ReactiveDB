// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks centroid quantiles directly.</summary>
public sealed class QuantileDigestTests
{
    /// <summary>Median probability.</summary>
    private const double Median = 0.5;

    /// <summary>Test repeat count.</summary>
    private const int RepeatCount = 10_000;

    /// <summary>Repeated observation.</summary>
    private const double Repeated = 7;

    /// <summary>Coprime stride for the permuted input.</summary>
    private const long Stride = 7919L;

    /// <summary>Maximum absolute error in ranks.</summary>
    private const int Tolerance = 200;

    /// <summary>Test lower tail.</summary>
    private const double LowerTail = 0.001;

    /// <summary>Test first percentile.</summary>
    private const double FirstPercentile = 0.01;

    /// <summary>Test first decile.</summary>
    private const double FirstDecile = 0.1;

    /// <summary>Test last decile.</summary>
    private const double LastDecile = 0.9;

    /// <summary>Test last percentile.</summary>
    private const double LastPercentile = 0.99;

    /// <summary>Test upper tail.</summary>
    private const double UpperTail = 0.999;

    /// <summary>Preserves singleton and repeated values across compression.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RepeatedValues()
    {
        var digest = new QuantileDigest();
        digest.Add(Repeated);
        await Assert.That(digest.Quantile(Median)).IsEqualTo(Repeated);
        for (var i = 0; i < RepeatCount; i++)
        {
            digest.Add(Repeated);
        }

        await Assert.That(digest.Quantile(0)).IsEqualTo(Repeated);
        await Assert.That(digest.Quantile(LastPercentile)).IsEqualTo(Repeated);
        await Assert.That(digest.Quantile(1)).IsEqualTo(Repeated);
    }

    /// <summary>Interpolates extreme finite values without overflow.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExtremeValues()
    {
        var digest = new QuantileDigest();
        digest.Add(double.MaxValue);
        digest.Add(-double.MaxValue);
        await Assert.That(digest.Quantile(0)).IsEqualTo(-double.MaxValue);
        await Assert.That(digest.Quantile(Median)).IsEqualTo(0.0);
        await Assert.That(digest.Quantile(1)).IsEqualTo(double.MaxValue);
        digest.Add(0);
        await Assert.That(digest.Quantile(Median)).IsEqualTo(0.0);
    }

    /// <summary>Checks order independence, tail precision and monotonic estimates.</summary>
    /// <param name="order">Input ordering.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2)]
    public async Task LargeStreams(int order)
    {
        const int count = 100_000;
        var digest = new QuantileDigest();
        for (var i = 0; i < count; i++)
        {
            var value = order switch
            {
                0 => i,
                1 => count - 1 - i,
                _ => (i * Stride) % count,
            };
            digest.Add(value);
        }

        await Assert.That(digest.Quantile(0)).IsEqualTo(0.0);
        await Assert.That(digest.Quantile(1)).IsEqualTo(count - 1.0);
        var previous = double.NegativeInfinity;
        foreach (var fraction in new[] { LowerTail, FirstPercentile, FirstDecile, Median, LastDecile, LastPercentile, UpperTail })
        {
            var actual = digest.Quantile(fraction);
            await Assert.That(actual >= previous).IsTrue();
            await Assert.That(Math.Abs(actual - ((fraction * count) - Median)) < Tolerance).IsTrue();
            previous = actual;
        }
    }
}
