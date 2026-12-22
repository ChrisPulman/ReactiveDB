// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks oriented cross products at extreme finite magnitudes.</summary>
public sealed class VectorMetricCrossTests
{
    /// <summary>Parallel and antiparallel vectors have a zero cross product even when their products overflow.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Cross_ParallelHugeVectors_ReturnsZero()
    {
        const double magnitude = 1E200;
        double[] vector = [magnitude, magnitude, magnitude];
        await CheckAsync(vector, vector, 0D, 0D, 0D);
        await CheckAsync(vector, [-magnitude, -magnitude, -magnitude], 0D, 0D, 0D);
    }

    /// <summary>Retains the finite difference of individually overflowing products and its orientation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Cross_NearlyParallelHugeVectors_RetainsDeterminant()
    {
        const int exponent = 530;
        const int incrementExponent = 478;
        const int resultExponent = exponent + incrementExponent;
        var magnitude = Math.ScaleB(1D, exponent);
        var increment = Math.ScaleB(1D, incrementExponent);
        var determinant = Math.ScaleB(1D, resultExponent);
        double[] baseline = [magnitude, magnitude, 0D];
        double[] perturbed = [magnitude, magnitude + increment, 0D];
        await CheckAsync(baseline, perturbed, 0D, 0D, determinant);
        await CheckAsync(perturbed, baseline, 0D, 0D, -determinant);
    }

    /// <summary>Uses the right-hand orientation for ordinary vectors.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Cross_OrdinaryVectors_PreservesOrientation()
    {
        const double two = 2D;
        const double three = 3D;
        const double four = 4D;
        const double five = 5D;
        const double six = 6D;
        await CheckAsync([1D, two, three], [four, five, six], -three, six, -three);
        await CheckAsync([four, five, six], [1D, two, three], three, -six, three);
    }

    /// <summary>Queries the three components and checks each numeric value.</summary>
    /// <param name="left">Left operand.</param>
    /// <param name="right">Right operand.</param>
    /// <param name="x">Expected first component.</param>
    /// <param name="y">Expected second component.</param>
    /// <param name="z">Expected third component.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckAsync(double[] left, double[] right, double x, double y, double z)
    {
        var inputs = new[] { (Left: left, Right: right) };
        var columns = new Dictionary<string, Func<(double[] Left, double[] Right), object?>> { ["a"] = static row => row.Left, ["b"] = static row => row.Right };
        var row = await inputs.ToAsyncEnumerable().QuerySql(
            "SELECT array_cross_product(a, b)[1] AS x, array_cross_product(a, b)[2] AS y, array_cross_product(a, b)[3] AS z FROM inputs",
            columns).SingleAsync();
        await Assert.That(row["x"]).IsEqualTo(x);
        await Assert.That(row["y"]).IsEqualTo(y);
        await Assert.That(row["z"]).IsEqualTo(z);
    }
}
