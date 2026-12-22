// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB.Tests;

/// <summary>Checks computed arithmetic independently of SQL plan binding.</summary>
public sealed class SqlComputedKernelTests
{
    /// <summary>Largest batch passed to the kernel.</summary>
    private const int MaximumBatch = 2048;

    /// <summary>Unchanged value surrounding the output span.</summary>
    private const double Guard = 137D;

    /// <summary>Checks scalar-equivalent arithmetic and output bounds for complete vectors and tails.</summary>
    /// <param name="operation">Arithmetic operator.</param>
    /// <param name="vector">Whether to request vector execution.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("+", false)]
    [Arguments("-", false)]
    [Arguments("*", false)]
    [Arguments("/", false)]
    [Arguments("//", false)]
    [Arguments("%", false)]
    [Arguments("+", true)]
    [Arguments("-", true)]
    [Arguments("*", true)]
    [Arguments("/", true)]
    [Arguments("//", true)]
    [Arguments("%", true)]
    public async Task Evaluate_MatchesScalarArithmeticAndRespectsOutputSpan(string operation, bool vector)
    {
        const int twoVectors = 2;
        const int guardCount = 2;
        const double two = 2D;
        const double three = 3D;
        double[] leftCases = [0D, -0D, 1D, -1D, double.PositiveInfinity, double.NegativeInfinity, double.NaN, double.MaxValue,
            double.Epsilon, -double.Epsilon, two, -two, three, -three, 0D, double.PositiveInfinity];
        double[] rightCases = [0D, -0D, -0D, 0D, double.NegativeInfinity, double.PositiveInfinity, 1D, two, two, -two, three, -three, two, -two, double.PositiveInfinity, double.PositiveInfinity];
        var width = Vector<double>.Count;
        int[] lengths = [0, 1, width - 1, width, width + 1, (width * twoVectors) - 1, width * twoVectors, (width * twoVectors) + 1, MaximumBatch];
        foreach (var length in lengths)
        {
            var left = new double[length];
            var right = new double[length];
            var output = new double[length + guardCount];
            Array.Fill(output, Guard);
            for (var i = 0; i < length; i++)
            {
                left[i] = leftCases[i % leftCases.Length];
                right[i] = rightCases[i % rightCases.Length];
            }

            SqlComputedKernel.Evaluate(left, right, output.AsSpan(1, length), operation, vector ? VectorExecution.Vector : VectorExecution.Scalar);
            await Assert.That(output[0]).IsEqualTo(Guard);
            await Assert.That(output[length + 1]).IsEqualTo(Guard);
            for (var i = 0; i < length; i++)
            {
                var expected = (double)SqlMath.Binary(left[i], right[i], operation)!;
                if (double.IsNaN(expected))
                {
                    await Assert.That(double.IsNaN(output[i + 1])).IsTrue();
                }
                else
                {
                    await Assert.That(BitConverter.DoubleToInt64Bits(output[i + 1])).IsEqualTo(BitConverter.DoubleToInt64Bits(expected));
                }
            }
        }
    }

    /// <summary>Rejects an unsupported operator before writing output.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Evaluate_RejectsUnsupportedOperator()
    {
        double[] output = [Guard];
        await Assert.That(() => SqlComputedKernel.Evaluate([1D], [1D], output, "invalid", VectorExecution.Scalar)).Throws<ArgumentException>();
        await Assert.That(output[0]).IsEqualTo(Guard);
    }
}
