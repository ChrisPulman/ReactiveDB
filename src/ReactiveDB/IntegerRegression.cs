// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB;

/// <summary>Exact integer pair totals and derived regression statistics.</summary>
[System.Diagnostics.DebuggerDisplay("Count = {Count}, SumProducts = {SumProducts}")]
public readonly record struct IntegerRegression
{
    /// <summary>Initializes a new instance of the <see cref="IntegerRegression"/> struct.</summary>
    /// <param name="x">Predictor moments.</param>
    /// <param name="y">Response moments.</param>
    /// <param name="sumProducts">Exact sum of predictor and response products.</param>
    internal IntegerRegression(IntegerMoments x, IntegerMoments y, Int128 sumProducts)
    {
        X = x;
        Y = y;
        SumProducts = sumProducts;
    }

    /// <summary>Gets moments of the predictor values in non-null pairs.</summary>
    public IntegerMoments X { get; }

    /// <summary>Gets moments of the response values in non-null pairs.</summary>
    public IntegerMoments Y { get; }

    /// <summary>Gets the number of non-null pairs.</summary>
    public long Count => X.Count;

    /// <summary>Gets the exact sum of paired products.</summary>
    public Int128 SumProducts { get; }

    /// <summary>Gets population covariance, or null for an empty sample.</summary>
    public double? PopulationCovariance => Count == 0 ? null : CenteredProduct / Count;

    /// <summary>Gets sample covariance, or null when fewer than two pairs exist.</summary>
    public double? SampleCovariance => Count < 2 ? null : CenteredProduct / (Count - 1);

    /// <summary>Gets Pearson correlation, or null when either variable is constant or empty.</summary>
    public double? Correlation
    {
        get
        {
            var xx = X.CenteredSquares;
            var yy = Y.CenteredSquares;
            return xx <= 0 || yy <= 0 ? null : Math.Clamp(CenteredProduct / Math.Sqrt(xx * yy), -1, 1);
        }
    }

    /// <summary>Gets the response-on-predictor slope, or null when the predictor is constant or empty.</summary>
    public double? Slope => X.CenteredSquares > 0 ? CenteredProduct / X.CenteredSquares : null;

    /// <summary>Gets the response-on-predictor intercept, or null when the predictor is constant or empty.</summary>
    public double? Intercept
    {
        get
        {
            if (X.CenteredSquares == 0)
            {
                return null;
            }

            // Each term is bounded by Count squared times 2^93. Subtract before converting
            // to double so a small intercept survives even at a large predictor offset.
            const long directLimit = 65_536;
            if (Count <= directLimit)
            {
                var numerator = (Y.Sum * X.SumSquares) - (X.Sum * SumProducts);
                return (double)numerator / (double)((Count * X.SumSquares) - (X.Sum * X.Sum));
            }

            var sum = (BigInteger)X.Sum;
            var squares = (BigInteger)X.SumSquares;
            var wideNumerator = ((BigInteger)Y.Sum * squares) - (sum * (BigInteger)SumProducts);
            return (double)wideNumerator / (double)((Count * squares) - (sum * sum));
        }
    }

    /// <summary>Gets the coefficient of determination, or null when the predictor is constant or empty.</summary>
    public double? RSquared
    {
        get
        {
            if (X.CenteredSquares <= 0)
            {
                return null;
            }

            if (Y.CenteredSquares <= 0)
            {
                return 1;
            }

            var correlation = Correlation!.Value;
            return correlation * correlation;
        }
    }

    /// <summary>Gets the centered cross-product while preserving integer cancellation.</summary>
    internal double CenteredProduct
    {
        get
        {
            var shifted = SumProducts - (X.Center * Y.Sum) - (Y.Center * X.Remainder);
            var (quotient, remainder) = Int128.DivRem(X.Remainder * Y.Remainder, Count);

            // Preserve the sign when the fraction rounds to one in double precision.
            var whole = shifted - quotient;
            return Int128.Abs(whole) <= 1
                ? (double)((whole * Count) - remainder) / Count
                : (double)whole - ((double)remainder / Count);
        }
    }

    /// <summary>Combines independent integer pair statistics without losing exact totals.</summary>
    /// <param name="other">Additional pair statistics.</param>
    /// <returns>The merged regression statistics.</returns>
    /// <exception cref="OverflowException">A total or pair count exceeds its supported range.</exception>
    public IntegerRegression Merge(IntegerRegression other) =>
        new(X.Merge(other.X), Y.Merge(other.Y), checked(SumProducts + other.SumProducts));
}
