// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks exact dense moments and paired products across block boundaries and tails.</summary>
public sealed class IntegerStatisticsDenseTests
{
    /// <summary>Largest tested dense block boundary.</summary>
    private const int LargeBlock = 65_536;

    /// <summary>Compares both dense kernels with independent Int128 scalar arithmetic.</summary>
    /// <param name="length">Input lane count.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2)]
    [Arguments(3)]
    [Arguments(7)]
    [Arguments(8)]
    [Arguments(15)]
    [Arguments(16)]
    [Arguments(31)]
    [Arguments(32)]
    [Arguments(63)]
    [Arguments(64)]
    [Arguments(65)]
    [Arguments(127)]
    [Arguments(128)]
    [Arguments(129)]
    [Arguments(2047)]
    [Arguments(2048)]
    [Arguments(2049)]
    [Arguments(LargeBlock - 1)]
    [Arguments(LargeBlock)]
    [Arguments(LargeBlock + 1)]
    public async Task DenseKernelsMatchScalarReference(int length)
    {
        var x = new int[length];
        var y = new int[length];
        Fill(x, y);

        Int128 sumX = 0;
        Int128 sumY = 0;
        Int128 squaresX = 0;
        Int128 squaresY = 0;
        Int128 products = 0;
        for (var index = 0; index < length; index++)
        {
            var left = (Int128)x[index];
            var right = (Int128)y[index];
            sumX += left;
            sumY += right;
            squaresX += left * left;
            squaresY += right * right;
            products += left * right;
        }

        var first = new IntegerBatch(x, null, null);
        var second = new IntegerBatch(y, null, null);
        var moments = first.MeasureIntegers(CancellationToken.None);
        var regression = first.RegressIntegers(second, CancellationToken.None);
        await Assert.That(moments.Count).IsEqualTo((long)length);
        await Assert.That(moments.Sum).IsEqualTo(sumX);
        await Assert.That(moments.SumSquares).IsEqualTo(squaresX);
        await Assert.That(regression.Count).IsEqualTo((long)length);
        await Assert.That(regression.X.Sum).IsEqualTo(sumX);
        await Assert.That(regression.X.SumSquares).IsEqualTo(squaresX);
        await Assert.That(regression.Y.Sum).IsEqualTo(sumY);
        await Assert.That(regression.Y.SumSquares).IsEqualTo(squaresY);
        await Assert.That(regression.SumProducts).IsEqualTo(products);
    }

    /// <summary>Fills deterministic signed arithmetic patterns and opposite endpoint pairs.</summary>
    /// <param name="x">Predictor buffer.</param>
    /// <param name="y">Response buffer.</param>
    private static void Fill(int[] x, int[] y)
    {
        const int predictorStep = 1_000_003;
        const int responseStep = 2_000_033;
        for (var index = 0; index < x.Length; index++)
        {
            x[index] = unchecked((index * predictorStep) + int.MinValue);
            y[index] = unchecked(int.MaxValue - (index * responseStep));
        }

        if (x.Length > 0)
        {
            x[0] = int.MinValue;
            y[0] = int.MaxValue;
        }

        if (x.Length <= 1)
        {
            return;
        }

        x[1] = int.MaxValue;
        y[1] = int.MinValue;
    }
}
