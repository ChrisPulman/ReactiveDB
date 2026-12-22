// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks DOUBLE membership against the shared SQL numeric comparison.</summary>
public sealed class SqlDoubleMembershipTests
{
    /// <summary>Integer immediately above the exact DOUBLE integer boundary.</summary>
    private const long AboveExactInteger = 9_007_199_254_740_993;

    /// <summary>Largest consecutive exact integer in the DOUBLE domain.</summary>
    private const long ExactIntegerBoundary = 9_007_199_254_740_992;

    /// <summary>Integer immediately below the DOUBLE precision boundary.</summary>
    private const long BelowExactInteger = 9_007_199_254_740_991;

    /// <summary>A second NaN bit pattern.</summary>
    private const ulong OtherNaNBits = 0x7ff8_0000_0000_0001;

    /// <summary>Numeric literals spanning integer, decimal, and floating domains.</summary>
    private static readonly object[] Literals =
    [
        0, 1, -1, 0L, long.MinValue, long.MaxValue,
        BelowExactInteger, ExactIntegerBoundary, AboveExactInteger,
        0M, 1M, -1M, 0.0000000000000000000000000001M, decimal.MinValue, decimal.MaxValue,
        0D, -0D, double.Epsilon, -double.Epsilon, 1D, Math.BitIncrement(1D), Math.BitDecrement(1D),
        (double)decimal.MinValue, (double)decimal.MaxValue, Math.BitDecrement((double)decimal.MaxValue),
        Math.BitIncrement((double)decimal.MinValue), double.MinValue, double.MaxValue,
        double.NegativeInfinity, double.PositiveInfinity, double.NaN, BitConverter.UInt64BitsToDouble(OtherNaNBits),
    ];

    /// <summary>DOUBLE probes include neighbors on both sides of comparison boundaries.</summary>
    private static readonly double[] Probes =
    [
        double.NaN, BitConverter.UInt64BitsToDouble(OtherNaNBits), double.NegativeInfinity, double.PositiveInfinity,
        double.MinValue, -1e300, (double)decimal.MinValue, Math.BitDecrement((double)decimal.MinValue),
        Math.BitIncrement((double)decimal.MinValue), (double)long.MinValue, -1D,
        -1e-28, -1e-29, -double.Epsilon, -0D, 0D, double.Epsilon, 1e-29, 1e-28,
        Math.BitDecrement(1D), 1D, Math.BitIncrement(1D), (double)ExactIntegerBoundary,
        Math.BitIncrement((double)ExactIntegerBoundary), (double)long.MaxValue,
        Math.BitDecrement((double)decimal.MaxValue), (double)decimal.MaxValue,
        Math.BitIncrement((double)decimal.MaxValue), 1e300, double.MaxValue,
    ];

    /// <summary>Every singleton matches SQL equality, including false results near each boundary.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SingletonsMatchSqlComparison()
    {
        foreach (var literal in Literals)
        {
            var membership = new SqlDoubleMembership();
            membership.Add(literal);
            foreach (var probe in Probes)
            {
                var expected = SqlComparison.Compare(probe, literal) == 0;
                await Assert.That((literal, probe, membership.Contains(probe))).IsEqualTo((literal, probe, expected));
            }
        }
    }

    /// <summary>Multiple inserted values use OR semantics without changing duplicate membership.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CombinedSetMatchesSqlComparison()
    {
        var membership = new SqlDoubleMembership();
        foreach (var probe in Probes)
        {
            await Assert.That(membership.Contains(probe)).IsFalse();
        }

        foreach (var literal in Literals)
        {
            membership.Add(literal);
            membership.Add(literal);
        }

        foreach (var probe in Probes)
        {
            var expected = false;
            foreach (var literal in Literals)
            {
                expected |= SqlComparison.Compare(probe, literal) == 0;
            }

            await Assert.That((probe, membership.Contains(probe))).IsEqualTo((probe, expected));
        }
    }

    /// <summary>Zero and NaN payloads are peers while rounded decimal endpoints remain distinct from exact endpoints.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExplicitBoundaries()
    {
        var zeros = new SqlDoubleMembership();
        zeros.Add(0M);
        await Assert.That(zeros.Contains(-0D)).IsTrue();
        await Assert.That(zeros.Contains(double.Epsilon)).IsFalse();
        await Assert.That(zeros.Contains(-double.Epsilon)).IsFalse();

        var nan = new SqlDoubleMembership();
        nan.Add(double.NaN);
        await Assert.That(nan.Contains(BitConverter.UInt64BitsToDouble(OtherNaNBits))).IsTrue();
        await Assert.That(nan.Contains(double.PositiveInfinity)).IsFalse();

        var endpoints = new SqlDoubleMembership();
        endpoints.Add(decimal.MaxValue);
        endpoints.Add(decimal.MinValue);
        await Assert.That(endpoints.Contains((double)decimal.MaxValue)).IsFalse();
        await Assert.That(endpoints.Contains((double)decimal.MinValue)).IsFalse();
        endpoints.Add(double.PositiveInfinity);
        await Assert.That(endpoints.Contains(double.PositiveInfinity)).IsTrue();
        await Assert.That(endpoints.Contains(double.NegativeInfinity)).IsFalse();
    }

    /// <summary>Unsupported literal types and null fail explicitly.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UnsupportedLiteralsAreRejected()
    {
        var membership = new SqlDoubleMembership();
        await Assert.That(() => membership.Add(null!)).Throws<ArgumentException>();
        await Assert.That(() => membership.Add("1")).Throws<ArgumentException>();
        await Assert.That(() => membership.Add(1F)).Throws<ArgumentException>();
    }
}
