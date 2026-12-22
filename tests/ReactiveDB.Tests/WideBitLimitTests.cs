// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB.Tests;

/// <summary>Verifies the decimal digit limit for wide integer bit operations.</summary>
public sealed class WideBitLimitTests
{
    /// <summary>The maximum number of decimal digits in an integer result.</summary>
    private const int MaximumDigits = 100_000;

    /// <summary>The radix used for the decimal digit limit.</summary>
    private const int DecimalRadix = 10;

    /// <summary>The offset just inside the complement boundary.</summary>
    private const int InsideOffset = 2;

    /// <summary>The mask that clears the least significant bit.</summary>
    private const int ClearLowBitMask = -2;

    /// <summary>The largest power of two exponent whose result has at most the maximum digits.</summary>
    private const int LastShift = 332_192;

    /// <summary>Checks that complement accepts the largest magnitude and rejects the next one.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Complement_AtDecimalLimit_ChecksResultMagnitude()
    {
        var limit = BigInteger.Pow(DecimalRadix, MaximumDigits);
        await Assert.That(SqlBits.Complement(limit - InsideOffset)).IsEqualTo((object)(-limit + 1));
        await Assert.That(() => SqlBits.Complement(limit - 1)).Throws<OverflowException>();
    }

    /// <summary>Checks shifts on both sides of the decimal digit limit.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Binary_LeftShift_EnforcesDecimalLimit()
    {
        var expected = BigInteger.One << LastShift;
        await Assert.That(SqlBits.Binary(BigInteger.One, LastShift, "<<")).IsEqualTo((object)expected);
        await Assert.That(static () => SqlBits.Binary(BigInteger.One, LastShift + 1, "<<")).Throws<OverflowException>();
    }

    /// <summary>Checks negative bitwise results that cross the magnitude limit by one.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Binary_NegativeBitwiseResultBeyondLimit_Throws()
    {
        var minimum = BigInteger.One - BigInteger.Pow(DecimalRadix, MaximumDigits);
        await Assert.That(() => SqlBits.Binary(minimum, ClearLowBitMask, "&")).Throws<OverflowException>();
        await Assert.That(() => SqlBits.Binary(minimum, 1, "^")).Throws<OverflowException>();
    }
}
