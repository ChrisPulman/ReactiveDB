// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks IEEE non-finite behavior of direct vector metrics.</summary>
public sealed class VectorMetricNonFiniteTests
{
    /// <summary>Positive infinity operand.</summary>
    private static readonly double[] Positive = [double.PositiveInfinity];

    /// <summary>Negative infinity operand.</summary>
    private static readonly double[] Negative = [double.NegativeInfinity];

    /// <summary>Single zero operand.</summary>
    private static readonly double[] Zero = [0D];

    /// <summary>Single unit operand.</summary>
    private static readonly double[] One = [1D];

    /// <summary>Largest finite positive operand.</summary>
    private static readonly double[] Maximum = [double.MaxValue];

    /// <summary>Largest finite negative magnitude.</summary>
    private static readonly double[] Minimum = [-double.MaxValue];

    /// <summary>Infinity followed by NaN.</summary>
    private static readonly double[] InfinityNaN = [double.PositiveInfinity, double.NaN];

    /// <summary>NaN followed by positive infinity.</summary>
    private static readonly double[] NaNInfinity = [double.NaN, double.PositiveInfinity];

    /// <summary>NaN followed by negative infinity.</summary>
    private static readonly double[] NaNNegativeInfinity = [double.NaN, double.NegativeInfinity];

    /// <summary>Opposite infinities for an indeterminate sum.</summary>
    private static readonly double[] OppositeInfinities = [double.PositiveInfinity, double.NegativeInfinity];

    /// <summary>Two zero components.</summary>
    private static readonly double[] Zeros = [0D, 0D];

    /// <summary>Two unit components.</summary>
    private static readonly double[] Ones = [1D, 1D];

    /// <summary>Cross-product input with two infinite components.</summary>
    private static readonly double[] CrossInfinities = [double.PositiveInfinity, double.PositiveInfinity, 1D];

    /// <summary>Three unit components.</summary>
    private static readonly double[] ThreeOnes = [1D, 1D, 1D];

    /// <summary>Cross-product input containing NaN.</summary>
    private static readonly double[] CrossNaN = [double.NaN, 0D, 1D];

    /// <summary>Right operand with infinity as the first product's right factor.</summary>
    private static readonly double[] RightLastInfinity = [1D, 1D, double.PositiveInfinity];

    /// <summary>Right operand with infinity as the second product's right factor.</summary>
    private static readonly double[] RightMiddleInfinity = [1D, double.PositiveInfinity, 1D];

    /// <summary>Distinguishes infinite distance, indeterminate differences and finite subtraction overflow.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DistanceNonFinite()
    {
        await Assert.That(double.IsNaN(SqlVector.Distance(Positive, Positive))).IsTrue();
        await Assert.That(double.IsPositiveInfinity(SqlVector.Distance(Positive, Negative))).IsTrue();
        await Assert.That(double.IsPositiveInfinity(SqlVector.Distance(Positive, Zero))).IsTrue();
        await Assert.That(double.IsPositiveInfinity(SqlVector.Distance(Maximum, Minimum))).IsTrue();
        await Assert.That(double.IsNaN(SqlVector.Distance(InfinityNaN, Zeros))).IsTrue();
        await Assert.That(double.IsNaN(SqlVector.Distance(NaNInfinity, Zeros))).IsTrue();
    }

    /// <summary>Retains undefined cosine results when infinities or NaNs participate.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SimilarityNonFinite()
    {
        await Assert.That(double.IsNaN(SqlVector.Similarity(Positive, One))).IsTrue();
        await Assert.That(double.IsNaN(SqlVector.Similarity(Positive, Positive))).IsTrue();
        await Assert.That(double.IsNaN(SqlVector.Similarity(InfinityNaN, Ones))).IsTrue();
        await Assert.That(double.IsNaN(SqlVector.Similarity(NaNNegativeInfinity, Ones))).IsTrue();
    }

    /// <summary>Preserves IEEE multiplication and accumulation for inner products.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DotNonFinite()
    {
        await Assert.That(double.IsPositiveInfinity(SqlVector.Dot(Positive, One))).IsTrue();
        await Assert.That(double.IsNegativeInfinity(SqlVector.Dot(Negative, One))).IsTrue();
        await Assert.That(double.IsNaN(SqlVector.Dot(Positive, Zero))).IsTrue();
        await Assert.That(double.IsNaN(SqlVector.Dot(OppositeInfinities, Ones))).IsTrue();
        await Assert.That(double.IsNaN(SqlVector.Dot(NaNInfinity, Ones))).IsTrue();
    }

    /// <summary>Computes each cross-product component using ordinary IEEE operations.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CrossNonFinite()
    {
        var result = (IReadOnlyList<object?>)SqlVector.Cross(CrossInfinities, ThreeOnes)!;
        await Assert.That(double.IsPositiveInfinity((double)result[0]!)).IsTrue();
        await Assert.That(double.IsNegativeInfinity((double)result[1]!)).IsTrue();
        await Assert.That(double.IsNaN((double)result[2]!)).IsTrue();

        var mixed = (IReadOnlyList<object?>)SqlVector.Cross(CrossNaN, ThreeOnes)!;
        await Assert.That(mixed[0]).IsEqualTo(-1D);
        await Assert.That(double.IsNaN((double)mixed[1]!)).IsTrue();
        await Assert.That(double.IsNaN((double)mixed[2]!)).IsTrue();
    }

    /// <summary>Preserves infinity in both right-hand determinant factor positions.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CrossRightHandInfinities()
    {
        var first = (IReadOnlyList<object?>)SqlVector.Cross(ThreeOnes, RightLastInfinity)!;
        await Assert.That(double.IsPositiveInfinity((double)first[0]!)).IsTrue();
        await Assert.That(double.IsNegativeInfinity((double)first[1]!)).IsTrue();
        await Assert.That(first[2]).IsEqualTo(0D);
        var second = (IReadOnlyList<object?>)SqlVector.Cross(ThreeOnes, RightMiddleInfinity)!;
        await Assert.That(double.IsNegativeInfinity((double)second[0]!)).IsTrue();
        await Assert.That(second[1]).IsEqualTo(0D);
        await Assert.That(double.IsPositiveInfinity((double)second[2]!)).IsTrue();
    }
}
