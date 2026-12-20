// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB.Tests;

/// <summary>Checks ordering and key normalization across extended integer domains.</summary>
public sealed class SqlExtendedIntegerKeyTests
{
    /// <summary>Width of an unsigned wide integer.</summary>
    private const int WideBits = 128;

    /// <summary>Exponent used to exceed floating point range.</summary>
    private const int ExtremeBits = 4096;

    /// <summary>Confirms equivalent values share hashes and fingerprints.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task EquivalentRepresentations()
    {
        const int ordinary = 42;
        object[] values = [new BigInteger(ordinary), (UInt128)ordinary, ordinary, (decimal)ordinary, (double)ordinary];
        foreach (var value in values)
        {
            await AssertEquivalent(values[0], value);
        }

        var boundary = BigInteger.One << WideBits;
        await AssertEquivalent(boundary, Math.ScaleB(1, WideBits));
        await AssertEquivalent(boundary - BigInteger.One, UInt128.MaxValue);
        await AssertEquivalent(new BigInteger(decimal.MaxValue), decimal.MaxValue);
        await AssertEquivalent(new BigInteger(decimal.MinValue), decimal.MinValue);
    }

    /// <summary>Distinguishes adjacent exact integers at rounded floating boundaries.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task BoundaryOrdering()
    {
        var boundary = BigInteger.One << WideBits;
        var floating = Math.ScaleB(1, WideBits);
        await AssertOrder(boundary - BigInteger.One, floating, -1);
        await AssertOrder(boundary + BigInteger.One, floating, 1);
        await AssertOrder(boundary, UInt128.MaxValue, 1);
        await AssertOrder(UInt128.MaxValue, UInt128.MaxValue - UInt128.One, 1);
        await AssertOrder(UInt128.One, double.NaN, -1);
        await AssertOrder(new BigInteger(decimal.MaxValue) + BigInteger.One, decimal.MaxValue, 1);
        await AssertOrder(new BigInteger(decimal.MinValue) - BigInteger.One, decimal.MinValue, -1);
        await AssertOrder(new BigInteger(decimal.MaxValue) - BigInteger.One, decimal.MaxValue, -1);
        await AssertOrder(new BigInteger(decimal.MinValue) + BigInteger.One, decimal.MinValue, 1);
    }

    /// <summary>Keeps finite arbitrary integers between infinities and below NaN.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ExtremeSignsAndNonfiniteValues()
    {
        var extreme = BigInteger.One << ExtremeBits;
        await AssertOrder(extreme, double.PositiveInfinity, -1);
        await AssertOrder(-extreme, double.NegativeInfinity, 1);
        await AssertOrder(extreme, double.NaN, -1);
        await AssertOrder(-extreme, double.NaN, -1);
        await AssertOrder(-extreme, extreme, -1);
        await AssertOrder(extreme, UInt128.MaxValue, 1);
        await AssertOrder(-extreme, decimal.MinValue, -1);
        await AssertOrder(extreme, double.MaxValue, 1);
        await AssertOrder(-extreme, double.MinValue, -1);
        await AssertEquivalent(extreme, BigInteger.Parse(extreme.ToString(System.Globalization.CultureInfo.InvariantCulture), System.Globalization.CultureInfo.InvariantCulture));
    }

    /// <summary>Checks comparison, hash and fingerprint equivalence.</summary>
    /// <param name="left">First representation.</param>
    /// <param name="right">Equivalent representation.</param>
    /// <returns>The assertion task.</returns>
    private static async Task AssertEquivalent(object left, object right)
    {
        await AssertOrder(left, right, 0);
        await Assert.That(SqlNumericKeys.Hash(left)).IsEqualTo(SqlNumericKeys.Hash(right));
        await Assert.That(SqlNumericKeys.Fingerprint(left)).IsEqualTo(SqlNumericKeys.Fingerprint(right));
    }

    /// <summary>Checks the comparison sign in both operand orders.</summary>
    /// <param name="left">First operand.</param>
    /// <param name="right">Second operand.</param>
    /// <param name="expected">Expected comparison sign.</param>
    /// <returns>The assertion task.</returns>
    private static async Task AssertOrder(object left, object right, int expected)
    {
        await Assert.That(Math.Sign(SqlNumericKeys.Compare(left, right))).IsEqualTo(expected);
        await Assert.That(Math.Sign(SqlNumericKeys.Compare(left: right, right: left))).IsEqualTo(-expected);
    }
}
