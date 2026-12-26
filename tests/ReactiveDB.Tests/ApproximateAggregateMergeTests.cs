// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Seeded distribution and partition evidence for AGGREGATE-10 and R14 G5.</summary>
public sealed class ApproximateAggregateMergeTests
{
    /// <summary>Small result cardinality.</summary>
    private const int Pair = 2;

    /// <summary>Hot-set size.</summary>
    private const int HotSet = 8;

    /// <summary>Skew distribution denominator.</summary>
    private const int Decile = 10;

    /// <summary>Sparse observations per partition.</summary>
    private const int SparseCount = 12;

    /// <summary>First reproducible seed.</summary>
    private const int FirstSeed = 17;

    /// <summary>Second reproducible seed.</summary>
    private const int SecondSeed = 871;

    /// <summary>Sparse union cardinality.</summary>
    private const long SparseUnion = 20L;

    /// <summary>Sparse union with one extra observation.</summary>
    private const long ExtendedUnion = 21L;

    /// <summary>Cardinality relative error bound.</summary>
    private const double CardinalityTolerance = 0.06;

    /// <summary>First dominant key probability numerator.</summary>
    private const int FirstWeight = 6;

    /// <summary>Combined dominant key probability numerator.</summary>
    private const int CombinedWeight = 9;

    /// <summary>Noise domain size.</summary>
    private const int NoiseDomain = 20_000;

    /// <summary>Heavy hitter observation count.</summary>
    private const int HeavyCount = 40_000;

    /// <summary>Median fraction.</summary>
    private const double Median = 0.5;

    /// <summary>Lower extreme coordinate.</summary>
    private const double Lower = -10.0;

    /// <summary>Upper extreme coordinate.</summary>
    private const double Upper = 10.0;

    /// <summary>Fractions covering tails and center.</summary>
    private static readonly double[] Fractions = [0.001, 0.01, 0.1, Median, 0.9, 0.99, 0.999];

    /// <summary>Checks exact sparse unions, promotion, empty partitions and idempotence.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DistinctSparseUnions()
    {
        var left = new SqlApproxDistinct();
        var right = new SqlApproxDistinct();
        left.Merge(right);
        await Assert.That(left.Result()).IsEqualTo(0L);
        for (var i = 0; i < SparseCount; i++)
        {
            left.Add(i);
            right.Add(i + HotSet);
        }

        left.Merge(left);
        await Assert.That(left.Result()).IsEqualTo((long)SparseCount);
        left.Merge(right);
        await Assert.That(left.Result()).IsEqualTo(SparseUnion);
        await Assert.That(right.Result()).IsEqualTo((long)SparseCount);
        left.Merge(right);
        await Assert.That(left.Result()).IsEqualTo(SparseUnion);
        var copy = new SqlApproxDistinct();
        copy.Add(-1);
        copy.Merge(left);
        await Assert.That(copy.Result()).IsEqualTo(ExtendedUnion);
        copy.Merge(copy);
        await Assert.That(copy.Result()).IsEqualTo(ExtendedUnion);
    }

    /// <summary>Compares cardinality unions to a serial sketch for seeded uniform and skewed keys.</summary>
    /// <param name="seed">Reproducible distribution seed.</param>
    /// <param name="skewed">Whether most observations repeat a small hot set.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(FirstSeed, false)]
    [Arguments(SecondSeed, false)]
    [Arguments(FirstSeed, true)]
    [Arguments(SecondSeed, true)]
    public async Task SeededDistinctMergeOrders(int seed, bool skewed)
    {
        const int partitions = 8;
        const int count = 40_000;
        var random = new SqlSampleRandom(seed);
        var exact = new HashSet<int>();
        var serial = new SqlApproxDistinct();
        var states = new SqlApproxDistinct[partitions];
        for (var i = 0; i < partitions; i++)
        {
            states[i] = new();
        }

        for (var i = 0; i < count; i++)
        {
            var limit = skewed && i % Decile != 0 ? HotSet : count;
            var value = (int)random.Below(limit);
            _ = exact.Add(value);
            serial.Add(value);
            states[i % partitions].Add(value);
        }

        var forward = new SqlApproxDistinct();
        var reverse = new SqlApproxDistinct();
        for (var i = 0; i < partitions; i++)
        {
            forward.Merge(states[i]);
            reverse.Merge(states[partitions - 1 - i]);
        }

        await Assert.That(forward.Result()).IsEqualTo(serial.Result());
        await Assert.That(reverse.Result()).IsEqualTo(serial.Result());
        await Assert.That(Math.Abs(serial.Result() - exact.Count) <= exact.Count * CardinalityTolerance).IsTrue();
        for (var width = 1; width < partitions; width *= Pair)
        {
            for (var i = 0; i < partitions; i += width * Pair)
            {
                states[i].Merge(states[i + width]);
            }
        }

        await Assert.That(states[0].Result()).IsEqualTo(serial.Result());
    }

    /// <summary>Checks empty and buffered partitions and rejects a self merge without changing the digest.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task QuantileMergeBoundaries()
    {
        var left = new QuantileDigest();
        var empty = new QuantileDigest();
        left.Merge(empty);
        var right = new QuantileDigest();
        right.Add(Lower);
        right.Add(Upper);
        left.Merge(right);
        await Assert.That(left.Quantile(0)).IsEqualTo(Lower);
        await Assert.That(left.Quantile(1)).IsEqualTo(Upper);
        await Assert.That(left.Quantile(Median)).IsEqualTo(0.0);
        await Assert.That(right.Quantile(Median)).IsEqualTo(0.0);
        await Assert.That(() => left.Merge(left)).Throws<ArgumentException>();
        await Assert.That(left.Quantile(Median)).IsEqualTo(0.0);
    }

    /// <summary>Measures merged digest rank error against exact seeded uniform, repeated and heavy-tail distributions.</summary>
    /// <param name="seed">Reproducible distribution seed.</param>
    /// <param name="distribution">Uniform, repeated or exponential observations.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(FirstSeed, 0)]
    [Arguments(SecondSeed, 0)]
    [Arguments(FirstSeed, 1)]
    [Arguments(SecondSeed, 1)]
    [Arguments(FirstSeed, 2)]
    [Arguments(SecondSeed, 2)]
    public async Task SeededQuantileMergeOrders(int seed, int distribution)
    {
        const int partitions = 8;
        const int count = 24_000;
        const double tolerance = 0.015;
        var random = new SqlSampleRandom(seed);
        var values = new double[count];
        var serial = new QuantileDigest();
        var states = new QuantileDigest[partitions];
        for (var i = 0; i < partitions; i++)
        {
            states[i] = new();
        }

        for (var i = 0; i < count; i++)
        {
            var uniform = random.NextDouble();
            var value = distribution switch
            {
                0 => uniform,
                1 => random.Below(HotSet),
                _ => -Math.Log(1 - uniform),
            };
            values[i] = value;
            serial.Add(value);
            states[i % partitions].Add(value);
        }

        var forward = new QuantileDigest();
        var reverse = new QuantileDigest();
        for (var i = 0; i < partitions; i++)
        {
            // Compress the source first, so merges must retain centroid weights.
            _ = states[i].Quantile(Median);
            forward.Merge(states[i]);
            reverse.Merge(states[partitions - 1 - i]);
        }

        for (var width = 1; width < partitions; width *= Pair)
        {
            for (var i = 0; i < partitions; i += width * Pair)
            {
                states[i].Merge(states[i + width]);
            }
        }

        Array.Sort(values);
        await CheckQuantileRanks(serial, values, tolerance, count);
        await CheckQuantileRanks(forward, values, tolerance, count);
        await CheckQuantileRanks(reverse, values, tolerance, count);
        await CheckQuantileRanks(states[0], values, tolerance, count);
    }

    /// <summary>Checks that seeded skew retains dominant keys despite a long tail of noise.</summary>
    /// <param name="seed">Reproducible input seed.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(FirstSeed)]
    [Arguments(SecondSeed)]
    public async Task SeededHeavyHitters(int seed)
    {
        var random = new SqlSampleRandom(seed);
        var monitor = new TopK<int>(Pair, null);
        for (var i = 0; i < HeavyCount; i++)
        {
            var draw = random.Below(Decile);
            var value = draw < FirstWeight ? 0 : 1;
            if (draw >= CombinedWeight)
            {
                value = Pair + (int)random.Below(NoiseDomain - Pair);
            }

            monitor.Add(value);
        }

        var result = monitor.Result()!;
        await Assert.That(result.Count).IsEqualTo(Pair);
        await Assert.That(result[0]).IsEqualTo(0);
        await Assert.That(result[1]).IsEqualTo(1);
    }

    /// <summary>Checks endpoint and rank bounds for one quantile digest.</summary>
    /// <param name="digest">Digest under test.</param>
    /// <param name="values">Sorted observations.</param>
    /// <param name="tolerance">Allowed rank error fraction.</param>
    /// <param name="count">Observation count.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckQuantileRanks(QuantileDigest digest, double[] values, double tolerance, int count)
    {
        await Assert.That(digest.Quantile(0)).IsEqualTo(values[0]);
        await Assert.That(digest.Quantile(1)).IsEqualTo(values[^1]);
        foreach (var fraction in Fractions)
        {
            var estimate = digest.Quantile(fraction);
            var lower = 0;
            var upper = 0;
            for (var i = 0; i < values.Length; i++)
            {
                if (values[i] < estimate)
                {
                    lower++;
                }

                if (values[i] <= estimate)
                {
                    upper++;
                }
            }

            await Assert.That(lower <= (fraction + tolerance) * count).IsTrue();
            await Assert.That(upper >= (fraction - tolerance) * count).IsTrue();
        }
    }
}
