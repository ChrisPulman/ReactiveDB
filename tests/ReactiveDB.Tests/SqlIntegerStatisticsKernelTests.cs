// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks integer statistics on SQL vector batches.</summary>
public sealed class SqlIntegerStatisticsKernelTests
{
    /// <summary>Selected nulls are excluded and repeated extreme values retain exact wide squares.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MeasuresNullableRepeatedSelection()
    {
        const long expectedCount = 5;
        const int repeats = 2;
        const int firstSmall = 9;
        const int secondSmall = 3;
        long[] values = [int.MinValue, firstSmall, int.MaxValue, -4, secondSmall];
        ulong[] validity = [0b10111];
        int[] selection = [2, 0, 1, 2, 4, 3];
        var batch = new VectorBatch<long>(VectorColumns.Flat<long>(values, validity), selection);
        var result = SqlIntegerStatistics.Measure(batch, CancellationToken.None);
        var minimum = (Int128)int.MinValue;
        var maximum = (Int128)int.MaxValue;
        var expectedSum = minimum + (repeats * maximum) + firstSmall + secondSmall;
        var expectedSquares = (minimum * minimum) + (repeats * maximum * maximum) + (firstSmall * firstSmall) + (secondSmall * secondSmall);
        await Assert.That(result.Count).IsEqualTo(expectedCount);
        await Assert.That(result.Sum).IsEqualTo(expectedSum);
        await Assert.That(result.SumSquares).IsEqualTo(expectedSquares);
    }

    /// <summary>Pairs independent selections by logical row and excludes either null operand.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RegressesSelectedNullablePairs()
    {
        const long expectedCount = 4;
        const int repeated = 2;
        const int smallPredictor = 8;
        const int smallResponse = 2;
        const int negativeResponse = -1;
        long[] predictorValues = [int.MinValue, int.MaxValue, smallPredictor, 9];
        ulong[] predictorValidity = [0b0111];
        int[] predictorSelection = [1, 0, 2, 3, 1, 0];
        long[] entries = [smallResponse, negativeResponse, int.MaxValue, int.MinValue];
        int[] codes = [0, 1, 2, 3];
        ulong[] responseValidity = [0b1011];
        int[] responseSelection = [3, 1, 0, 1, 2, 3];
        var x = new VectorBatch<long>(VectorColumns.Flat<long>(predictorValues, predictorValidity), predictorSelection);
        var y = new VectorBatch<long>(VectorColumns.Dictionary<long>(entries, codes, responseValidity), responseSelection);
        var result = SqlIntegerStatistics.Regress(x, y, CancellationToken.None);
        var minimum = (Int128)int.MinValue;
        var maximum = (Int128)int.MaxValue;
        await Assert.That(result.Count).IsEqualTo(expectedCount);
        await Assert.That(result.X.Sum).IsEqualTo(maximum + (repeated * minimum) + smallPredictor);
        await Assert.That(result.Y.Sum).IsEqualTo((repeated * minimum) + negativeResponse + smallResponse);
        await Assert.That(result.X.SumSquares).IsEqualTo((maximum * maximum) + (repeated * minimum * minimum) + (smallPredictor * smallPredictor));
        await Assert.That(result.Y.SumSquares).IsEqualTo((repeated * minimum * minimum) + (negativeResponse * negativeResponse) + (smallResponse * smallResponse));
        await Assert.That(result.SumProducts).IsEqualTo((maximum * minimum) + (minimum * negativeResponse) + (smallPredictor * smallResponse) + (minimum * minimum));
    }

    /// <summary>Empty batches yield empty statistics and canceled tokens still fail.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EmptyAndPreCanceledBatches()
    {
        VectorBatch<long> empty = default;
        await Assert.That(SqlIntegerStatistics.Measure(empty, CancellationToken.None)).IsEqualTo(default(IntegerMoments));
        await Assert.That(SqlIntegerStatistics.Regress(empty, empty, CancellationToken.None)).IsEqualTo(default(IntegerRegression));
        using var source = new CancellationTokenSource();
        await source.CancelAsync();
        await Assert.That(() => SqlIntegerStatistics.Measure(empty, source.Token)).Throws<OperationCanceledException>();
        await Assert.That(() => SqlIntegerStatistics.Regress(empty, empty, source.Token)).Throws<OperationCanceledException>();
        var nonempty = new VectorBatch<long>(VectorColumns.Constant(1L, false, 1), null);
        await Assert.That(() => SqlIntegerStatistics.Measure(nonempty, source.Token)).Throws<OperationCanceledException>();
        await Assert.That(() => SqlIntegerStatistics.Regress(nonempty, nonempty, source.Token)).Throws<OperationCanceledException>();
    }

    /// <summary>Exercises sequence, constant and absent validity inputs without a selection.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task EncodedInputsPreserveValidity()
    {
        const int length = 3;
        const int total = 6;
        var sequence = new VectorBatch<long>(VectorColumns.Sequence(1, 1, length), null);
        var response = new VectorBatch<long>(VectorColumns.Constant(1L, false, length), null);
        var result = SqlIntegerStatistics.Regress(sequence, response, CancellationToken.None);
        await Assert.That(result.SumProducts).IsEqualTo((Int128)total);
        var missing = new VectorBatch<long>(VectorColumns.Constant(1L, true, length), null);
        await Assert.That(SqlIntegerStatistics.Measure(missing, CancellationToken.None).Count).IsEqualTo(0L);
        long[] values = [1L];
        var flat = new VectorBatch<long>(VectorColumns.Flat<long>(values, null), null);
        await Assert.That(SqlIntegerStatistics.Measure(flat, CancellationToken.None).Count).IsEqualTo(1L);
        await Assert.That(() => VectorColumns.Flat<long>(values, ReadOnlyMemory<ulong>.Empty)).Throws<ArgumentException>();
    }

    /// <summary>Distinct and weighted row accumulators preserve their independent representations.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task OtherPairStatesRemainIndependent()
    {
        await Assert.That(SqlPairedStats.Supports("corr")).IsTrue();
        var pairs = new SqlPairedStats();
        pairs.Add(1, 1, true);
        pairs.Add(1, 1, true);
        await Assert.That(SqlPairedStats.Read(pairs, "REGR_COUNT")).IsEqualTo(1U);
        await Assert.That(SqlPairedStats.Read(null, "WEIGHTED_AVG")).IsNull();
        await Assert.That(SqlPairedStats.Read(new Weighted(), "WAVG")).IsEqualTo(1D);
    }

    /// <summary>Provides a weighted row result.</summary>
    private sealed class Weighted : ISqlWeightedResult
    {
        /// <inheritdoc/>
        public double Result => 1D;
    }
}
