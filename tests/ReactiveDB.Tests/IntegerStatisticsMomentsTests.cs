// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks exact integer moments and derived statistics.</summary>
public sealed class IntegerStatisticsMomentsTests
{
    /// <summary>Nonuniform value.</summary>
    private const int Three = 3;

    /// <summary>Constant value.</summary>
    private const int Six = 6;

    /// <summary>Midpoint of the nonuniform fixture.</summary>
    private const int Split = 2;

    /// <summary>Expected number of nonuniform samples.</summary>
    private const long Four = 4;

    /// <summary>Sum of the constant inputs.</summary>
    private const int ConstantSum = 18;

    /// <summary>Sum of squared constant inputs.</summary>
    private const int ConstantSquares = 108;

    /// <summary>Sum of the nonuniform inputs.</summary>
    private const int NonuniformSum = 8;

    /// <summary>Sum of squared nonuniform inputs.</summary>
    private const int NonuniformSquares = 20;

    /// <summary>Single negative value.</summary>
    private static readonly int[] Single = [-1];

    /// <summary>Three identical values.</summary>
    private static readonly int[] Constant = [Six, Six, Six];

    /// <summary>Symmetric nonuniform values.</summary>
    private static readonly int[] Nonuniform = [1, 1, Three, Three];

    /// <summary>Validity mask marking all physical values null.</summary>
    private static readonly ulong[] NoValidValues = [0];

    /// <summary>Empty and all-null batches have zero exact accumulators and no derived values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EmptyAndAllNull()
    {
        var empty = default(IntegerBatch).MeasureIntegers(CancellationToken.None);
        var allNull = new IntegerBatch(Constant, NoValidValues, null).MeasureIntegers(CancellationToken.None);
        var streamed = await AsyncEnumerable.Empty<IntegerBatch>().MeasureIntegersAsync(CancellationToken.None);
        await CheckEmptyAsync(default);
        await CheckEmptyAsync(empty);
        await CheckEmptyAsync(allNull);
        await CheckEmptyAsync(streamed);
    }

    /// <summary>A singleton has a population variance of zero and no sample variance.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Singleton()
    {
        var result = new IntegerBatch(Single, null, null).MeasureIntegers(CancellationToken.None);
        await Assert.That(result.Count).IsEqualTo(1L);
        await Assert.That(result.Sum).IsEqualTo((Int128)(-1));
        await Assert.That(result.SumSquares).IsEqualTo((Int128)1);
        await Assert.That(result.Mean).IsEqualTo((double?)(-1));
        await Assert.That(result.PopulationVariance).IsEqualTo((double?)0);
        await Assert.That(result.PopulationStandardDeviation).IsEqualTo((double?)0);
        await Assert.That(result.SampleVariance).IsNull();
        await Assert.That(result.SampleStandardDeviation).IsNull();
    }

    /// <summary>Several equal inputs have zero population and sample dispersion.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ConstantValues()
    {
        var result = new IntegerBatch(Constant, null, null).MeasureIntegers(CancellationToken.None);
        await Assert.That(result.Count).IsEqualTo((long)Three);
        await Assert.That(result.Sum).IsEqualTo((Int128)ConstantSum);
        await Assert.That(result.SumSquares).IsEqualTo((Int128)ConstantSquares);
        await Assert.That(result.Mean).IsEqualTo((double?)Six);
        await Assert.That(result.PopulationVariance).IsEqualTo((double?)0);
        await Assert.That(result.SampleVariance).IsEqualTo((double?)0);
        await Assert.That(result.PopulationStandardDeviation).IsEqualTo((double?)0);
        await Assert.That(result.SampleStandardDeviation).IsEqualTo((double?)0);
    }

    /// <summary>Known nonuniform moments agree across scalar, batch-stream and raw-memory paths.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NonuniformValues()
    {
        var result = new IntegerBatch(Nonuniform, null, null).MeasureIntegers(CancellationToken.None);
        IntegerBatch[] batches = [default, new(Nonuniform.AsMemory(0, Split), null, null), new(Nonuniform.AsMemory(Split), null, null), default];
        ReadOnlyMemory<int>[] memory = [default, Nonuniform.AsMemory(0, Split), Nonuniform.AsMemory(Split), default];
        var fromBatches = await batches.ToAsyncEnumerable().MeasureIntegersAsync(CancellationToken.None);
        var fromMemory = await memory.ToAsyncEnumerable().MeasureIntegersAsync(CancellationToken.None);
        await Assert.That(fromBatches).IsEqualTo(result);
        await Assert.That(fromMemory).IsEqualTo(result);
        await Assert.That(result.Count).IsEqualTo(Four);
        await Assert.That(result.Sum).IsEqualTo((Int128)NonuniformSum);
        await Assert.That(result.SumSquares).IsEqualTo((Int128)NonuniformSquares);
        await Assert.That(result.Mean).IsEqualTo((double?)Split);
        await Assert.That(result.PopulationVariance).IsEqualTo((double?)1);
        await Assert.That(result.SampleVariance).IsEqualTo((double?)((double)Four / Three));
        await Assert.That(result.PopulationStandardDeviation).IsEqualTo((double?)1);
        await Assert.That(result.SampleStandardDeviation).IsEqualTo((double?)Math.Sqrt((double)Four / Three));
    }

    /// <summary>Checks the complete empty-moments contract.</summary>
    /// <param name="result">Empty result.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckEmptyAsync(IntegerMoments result)
    {
        await Assert.That(result.Count).IsEqualTo(0L);
        await Assert.That(result.Sum).IsEqualTo((Int128)0);
        await Assert.That(result.SumSquares).IsEqualTo((Int128)0);
        await Assert.That(result.Mean).IsNull();
        await Assert.That(result.PopulationVariance).IsNull();
        await Assert.That(result.SampleVariance).IsNull();
        await Assert.That(result.PopulationStandardDeviation).IsNull();
        await Assert.That(result.SampleStandardDeviation).IsNull();
    }
}
