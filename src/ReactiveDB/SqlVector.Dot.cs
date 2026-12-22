// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;
using System.Numerics;

namespace ReactiveDB;

/// <summary>Computes numeric vector metrics without intermediate arrays.</summary>
internal static partial class SqlVector
{
    /// <summary>Binary exponent of the integer units used by the exact dot product.</summary>
    private const int ProductExponent = 2 * SqlFloatingTail.MinimumExponent;

    /// <summary>Calculates a compensated inner product, recovering finite overflow when possible.</summary>
    /// <param name="a">First vector.</param>
    /// <param name="b">Second vector.</param>
    /// <returns>Inner product.</returns>
    /// <exception cref="FormatException">A component is null.</exception>
    internal static double Dot(IList a, IList b)
    {
        var sum = 0D;
        var correction = 0D;
        for (var i = 0; i < a.Count; i++)
        {
            var left = Number(a[i]);
            var right = Number(b[i]);
            var product = left * right;
            var next = sum + product;
            if (!double.IsFinite(next) || (double.IsSubnormal(product) || (product == 0 && left != 0 && right != 0)))
            {
                return ExactDot(a, b);
            }

            correction += Math.Abs(sum) >= Math.Abs(product) ? (sum - next) + product : (product - next) + sum;
            sum = next;
        }

        var result = sum + correction;
        return double.IsFinite(result) ? result : ExactDot(a, b);
    }

    /// <summary>Preserves ordinary IEEE evaluation when an input is non-finite.</summary>
    /// <param name="a">First vector.</param>
    /// <param name="b">Second vector.</param>
    /// <returns>Sequential IEEE dot product.</returns>
    private static double IeeeDot(IList a, IList b)
    {
        var sum = 0D;
        for (var i = 0; i < a.Count; i++)
        {
            sum += Number(a[i]) * Number(b[i]);
        }

        return sum;
    }

    /// <summary>Accumulates finite products exactly in units of 2 to the power of <see cref="ProductExponent"/>.</summary>
    /// <param name="a">First vector.</param>
    /// <param name="b">Second vector.</param>
    /// <returns>Rounded dot product, or sequential IEEE behavior for non-finite inputs.</returns>
    private static double ExactDot(IList a, IList b)
    {
        var sum = BigInteger.Zero;
        for (var i = 0; i < a.Count; i++)
        {
            var left = Number(a[i]);
            var right = Number(b[i]);
            if (!double.IsFinite(left) || !double.IsFinite(right))
            {
                return IeeeDot(a, b);
            }

            var (leftValue, leftExponent) = SqlFloatingTail.Components(left);
            var (rightValue, rightExponent) = SqlFloatingTail.Components(right);
            sum += (leftValue * rightValue) << (leftExponent + rightExponent - ProductExponent);
        }

        return SqlIntegerRatio.Divide(sum, BigInteger.One << -ProductExponent);
    }
}
