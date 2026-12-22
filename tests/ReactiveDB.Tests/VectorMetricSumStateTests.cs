// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks reversible wide floating contributions in aggregate state.</summary>
public sealed class VectorMetricSumStateTests
{
    /// <summary>Finite input outside the decimal magnitude range.</summary>
    private const double Huge = 1e300;

    /// <summary>Nonzero input below the decimal scale range.</summary>
    private const double Tiny = 1e-300;

    /// <summary>Ordinary decimal contribution.</summary>
    private const decimal Ordinary = 3M;

    /// <summary>Two non-null input contributions.</summary>
    private const long PairCount = 2;

    /// <summary>Tracks the floating result domain until the last exceptional contribution leaves.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RemovalRestoresOrdinaryDomain()
    {
        SqlSum sum = default;
        sum.Add(Huge, false);
        sum.Add(Tiny, false);
        sum.Add(Ordinary, false);
        await Assert.That(sum.Value).IsEqualTo(Huge);
        sum.Add(Huge, true);
        await Assert.That(sum.Value).IsEqualTo((double)Ordinary);
        await Assert.That(sum.Value.GetType()).IsEqualTo(typeof(double));
        await Assert.That(sum.Average(PairCount)).IsEqualTo((double)Ordinary / PairCount);
        sum.Add(Ordinary, true);
        await Assert.That(sum.Value).IsEqualTo(Tiny);
        await Assert.That(sum.Average(1)).IsEqualTo(Tiny);
        sum.Add(Tiny, true);
        await Assert.That(sum.Value).IsEqualTo(0M);
        await Assert.That(sum.Value.GetType()).IsEqualTo(typeof(decimal));
        sum.Add(Ordinary, false);
        await Assert.That(sum.Average(1)).IsEqualTo(Ordinary);
    }

    /// <summary>Merges exceptional input domains and retains independent value-copy state.</summary>
    /// <param name="exceptional">Wide or tiny floating input.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(Huge)]
    [Arguments(Tiny)]
    public async Task MergeAndCopyIndependence(double exceptional)
    {
        SqlSum left = default;
        left.Add(Ordinary, false);
        SqlSum right = default;
        right.Add(exceptional, false);
        var copy = left;
        left.Merge(right);
        await Assert.That(left.Value).IsEqualTo((double)Ordinary + exceptional);
        await Assert.That(left.Value.GetType()).IsEqualTo(typeof(double));
        await Assert.That(left.Average(PairCount)).IsEqualTo(((double)Ordinary + exceptional) / PairCount);
        await Assert.That(copy.Value).IsEqualTo(Ordinary);
        left.Add(exceptional, true);
        await Assert.That(left.Value).IsEqualTo(Ordinary);
        await Assert.That(left.Value.GetType()).IsEqualTo(typeof(decimal));
        await Assert.That(right.Value).IsEqualTo(exceptional);
        right.Add(exceptional, true);
        await Assert.That(right.Value).IsEqualTo(0M);
        await Assert.That(copy.Value).IsEqualTo(Ordinary);
    }

    /// <summary>Removing an exceptional value from a copy leaves its source intact.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExceptionalCopyIndependence()
    {
        SqlSum original = default;
        original.Add(Tiny, false);
        var copy = original;
        copy.Add(Tiny, true);
        copy.Add(Ordinary, false);
        await Assert.That(original.Value).IsEqualTo(Tiny);
        await Assert.That(copy.Value).IsEqualTo(Ordinary);
        original.Merge(default);
        await Assert.That(original.Value).IsEqualTo(Tiny);
    }
}
