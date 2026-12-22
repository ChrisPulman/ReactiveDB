// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks nullable computed double sort keys against scalar SQL ordering.</summary>
public sealed class SqlComputedPeerNullTests
{
    /// <summary>Nullable computed keys preserve scalar ordering and peer equality for every sort policy.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CompareComputed_NullAndDoubleValues_MatchesScalarOrder()
    {
        const double Unit = 1.0;
        const ulong OtherNaNBits = 0x7ff8000000000001UL;
        const int ComputedOffset = ~0;
        double?[] values =
        [
            null, double.NegativeInfinity, -double.MaxValue, (double)decimal.MinValue,
            -Unit, -double.Epsilon, -0.0, 0.0, double.Epsilon, Unit,
            Math.BitIncrement(Unit), (double)decimal.MaxValue, double.MaxValue,
            double.PositiveInfinity, double.NaN, BitConverter.UInt64BitsToDouble(OtherNaNBits),
        ];

        foreach (var descending in new[] { false, true })
        {
            foreach (var nullsFirst in new[] { false, true })
            {
                var order = new SqlOrder("value", descending, nullsFirst);
                var key = new SqlVectorizedSortKey(ComputedOffset, SqlVectorizedKind.Double, order);
                foreach (var left in values)
                {
                    foreach (var right in values)
                    {
                        var expected = Math.Sign(order.Compare(left, right));
                        var actual = Math.Sign(key.CompareComputed(Bits(left), Bits(right)));
                        await Assert.That(actual).IsEqualTo(expected);
                    }
                }
            }
        }
    }

    /// <summary>Converts a nullable double into its computed lane representation.</summary>
    /// <param name="value">Value to encode.</param>
    /// <returns>The raw bits, or null for a null key.</returns>
    private static long? Bits(double? value) => value is { } number ? BitConverter.DoubleToInt64Bits(number) : null;
}
