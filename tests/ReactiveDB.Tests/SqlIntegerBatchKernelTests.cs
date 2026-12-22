// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB.Tests;

/// <summary>Checks the unchecked integer batch arithmetic independently of its caller's overflow checks.</summary>
public sealed class SqlIntegerBatchKernelTests
{
    /// <summary>Checks arithmetic and output boundaries for complete vectors and tails.</summary>
    /// <param name="operation">Arithmetic operator.</param>
    /// <param name="vector">Whether to request vector execution.</param>
    /// <returns>Test completion.</returns>
    /// <exception cref="InvalidOperationException">The test is supplied an unknown operator.</exception>
    [Test]
    [Arguments("+", false)]
    [Arguments("-", false)]
    [Arguments("*", false)]
    [Arguments("+", true)]
    [Arguments("-", true)]
    [Arguments("*", true)]
    public async Task Evaluate_WrapsArithmeticAndRespectsOutputSpan(string operation, bool vector)
    {
        const long guard = 137;
        const int maximumBatch = 2048;
        const int twoVectors = 2;
        const int guardCount = 2;
        long[] leftCases = [long.MaxValue, long.MinValue, long.MinValue, long.MaxValue, -1, 0, 1, 2, -3, 3_037_000_500L, -3_037_000_500L];
        long[] rightCases = [1, -1, 2, long.MaxValue, long.MinValue, long.MaxValue, long.MinValue, -3, 2, 3_037_000_500L, 3_037_000_500L];
        var width = Vector<long>.Count;
        int[] lengths = [0, 1, width - 1, width, width + 1, (width * twoVectors) - 1, width * twoVectors, (width * twoVectors) + 1, maximumBatch];
        foreach (var length in lengths)
        {
            var left = new long[length];
            var right = new long[length];
            var output = new long[length + guardCount];
            Array.Fill(output, guard);
            for (var i = 0; i < length; i++)
            {
                left[i] = leftCases[i % leftCases.Length];
                right[i] = rightCases[i % rightCases.Length];
            }

            SqlIntegerKernel.Evaluate(left, right, output.AsSpan(1, length), operation, vector ? VectorExecution.Vector : VectorExecution.Scalar);

            await Assert.That(output[0]).IsEqualTo(guard);
            await Assert.That(output[length + 1]).IsEqualTo(guard);
            for (var i = 0; i < length; i++)
            {
                var expected = operation switch
                {
                    "+" => unchecked(left[i] + right[i]),
                    "-" => unchecked(left[i] - right[i]),
                    "*" => unchecked(left[i] * right[i]),
                    _ => throw new InvalidOperationException(),
                };
                await Assert.That(output[i + 1]).IsEqualTo(expected);
            }
        }
    }
}
