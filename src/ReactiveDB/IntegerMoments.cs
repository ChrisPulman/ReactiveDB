// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Exact integer totals and derived moments of non-null inputs.</summary>
[System.Diagnostics.DebuggerDisplay("Count = {Count}, Sum = {Sum}")]
public readonly record struct IntegerMoments
{
    /// <summary>Initializes a new instance of the <see cref="IntegerMoments"/> struct.</summary>
    /// <param name="count">Number of non-null inputs.</param>
    /// <param name="sum">Exact input sum.</param>
    /// <param name="sumSquares">Exact sum of squared inputs.</param>
    internal IntegerMoments(long count, Int128 sum, Int128 sumSquares)
    {
        Count = count;
        Sum = sum;
        SumSquares = sumSquares;
    }

    /// <summary>Gets the number of non-null inputs.</summary>
    public long Count { get; }

    /// <summary>Gets the exact sum of inputs.</summary>
    public Int128 Sum { get; }

    /// <summary>Gets the exact sum of squared inputs.</summary>
    public Int128 SumSquares { get; }

    /// <summary>Gets the mean, or null for empty input.</summary>
    public double? Mean => Count == 0 ? null : (double)Sum / Count;

    /// <summary>Gets the population variance, or null for empty input.</summary>
    public double? PopulationVariance => Count == 0 ? null : CenteredSquares / Count;

    /// <summary>Gets the sample variance, or null for fewer than two inputs.</summary>
    public double? SampleVariance => Count < 2 ? null : CenteredSquares / (Count - 1);

    /// <summary>Gets the population standard deviation, or null for empty input.</summary>
    public double? PopulationStandardDeviation => PopulationVariance is { } variance ? Math.Sqrt(variance) : null;

    /// <summary>Gets the sample standard deviation, or null for fewer than two inputs.</summary>
    public double? SampleStandardDeviation => SampleVariance is { } variance ? Math.Sqrt(variance) : null;

    /// <summary>Gets the nearest integer to the mean, rounding midpoint values away from zero.</summary>
    internal Int128 Center
    {
        get
        {
            if (Count == 0)
            {
                return 0;
            }

            const int twice = 2;
            var center = Sum / Count;
            var remainder = Sum % Count;
            if ((remainder * twice) >= Count)
            {
                return center + 1;
            }

            return (remainder * twice) <= -(Int128)Count ? center - 1 : center;
        }
    }

    /// <summary>Gets the signed difference between the exact sum and the centered sum.</summary>
    internal Int128 Remainder => Count == 0 ? 0 : Sum - (Center * Count);

    /// <summary>Gets the sum of squared deviations from the mean, or zero for empty input.</summary>
    internal double CenteredSquares
    {
        get
        {
            if (Count == 0)
            {
                return 0;
            }

            var center = Center;
            var remainder = Sum - (center * Count);
            var shiftedSquares = SumSquares - (center * (Sum + remainder));
            var remainderValue = (double)remainder;
            return Math.Max(0, (double)shiftedSquares - ((remainderValue * remainderValue) / Count));
        }
    }

    /// <summary>Combines exact totals from two disjoint sets of inputs.</summary>
    /// <param name="other">The other set of moments.</param>
    /// <returns>Combined moments.</returns>
    /// <exception cref="OverflowException">The combined count or exact totals exceed their supported range.</exception>
    public IntegerMoments Merge(IntegerMoments other) =>
        new(checked(Count + other.Count), checked(Sum + other.Sum), checked(SumSquares + other.SumSquares));
}
