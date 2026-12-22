// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB.Tests;

/// <summary>Checks decimal precision limits against exact integer boundaries.</summary>
public sealed class BigLimitBoundaryTests
{
    /// <summary>Decimal radix.</summary>
    private const int DecimalRadix = 10;

    /// <summary>Checks the threshold metadata and both sides of the signed magnitude boundary.</summary>
    /// <param name="digits">Decimal digit budget.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(1)]
    [Arguments(2)]
    [Arguments(3)]
    [Arguments(8)]
    [Arguments(40)]
    [Arguments(256)]
    [Arguments(99_999)]
    public async Task Fits_ExactDecimalBoundary(int digits)
    {
        var limit = new SqlBigNumberLimit(digits);
        var boundary = BigInteger.Pow(DecimalRadix, digits);
        var largest = boundary - BigInteger.One;

        await Assert.That(limit.Digits).IsEqualTo(digits);
        await Assert.That(limit.Bits).IsEqualTo(boundary.GetBitLength());
        await Assert.That(limit.Fits(BigInteger.Zero)).IsTrue();
        await Assert.That(limit.Fits(BigInteger.One)).IsTrue();
        await Assert.That(limit.Fits(-BigInteger.One)).IsTrue();
        await Assert.That(limit.Fits(largest)).IsTrue();
        await Assert.That(limit.Fits(-largest)).IsTrue();
        await Assert.That(limit.Fits(boundary)).IsFalse();
        await Assert.That(limit.Fits(-boundary)).IsFalse();
        await Assert.That(limit.Fits(boundary + BigInteger.One)).IsFalse();
        await Assert.That(limit.Fits(-boundary - BigInteger.One)).IsFalse();
    }
}
