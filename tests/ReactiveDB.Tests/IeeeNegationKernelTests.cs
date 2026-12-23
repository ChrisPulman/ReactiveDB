// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks exact sign-bit negation without changing floating types or NaN payloads.</summary>
public sealed class IeeeNegationKernelTests
{
    /// <summary>Checks zeros, finite extrema, subnormals, infinities and signed NaN payloads.</summary>
    /// <param name="bits">IEEE binary32 payload.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(int.MinValue)]
    [Arguments(1)]
    [Arguments(unchecked((int)0x80000001))]
    [Arguments(0x3f800000)]
    [Arguments(unchecked((int)0xbf800000))]
    [Arguments(0x7f7fffff)]
    [Arguments(0x7f800000)]
    [Arguments(unchecked((int)0xff800000))]
    [Arguments(0x7fc12345)]
    [Arguments(unchecked((int)0xffc54321))]
    [Arguments(0x7f812345)]
    public async Task SingleBits(int bits)
    {
        var value = BitConverter.Int32BitsToSingle(bits);
        var result = SqlMath.Negate(value);
        await Assert.That(result!.GetType()).IsEqualTo(typeof(float));
        await Assert.That(BitConverter.SingleToInt32Bits((float)result)).IsEqualTo(bits ^ int.MinValue);
        await Assert.That(BitConverter.SingleToInt32Bits((float)SqlMath.Negate(result)!)).IsEqualTo(bits);
    }

    /// <summary>Checks binary64 sign inversion and exact payload restoration.</summary>
    /// <param name="bits">IEEE binary64 payload.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(0L)]
    [Arguments(long.MinValue)]
    [Arguments(1L)]
    [Arguments(-9_223_372_036_854_775_807L)]
    [Arguments(0x3ff0000000000000L)]
    [Arguments(-4_616_189_618_054_758_400L)]
    [Arguments(0x7fefffffffffffffL)]
    [Arguments(0x7ff0000000000000L)]
    [Arguments(-4_503_599_627_370_496L)]
    [Arguments(0x7ff8123456789abcL)]
    [Arguments(-2_062_898_847_210_683L)]
    [Arguments(0x7ff0123456789abcL)]
    public async Task DoubleBits(long bits)
    {
        var value = BitConverter.Int64BitsToDouble(bits);
        var result = SqlMath.Negate(value);
        await Assert.That(result!.GetType()).IsEqualTo(typeof(double));
        await Assert.That(BitConverter.DoubleToInt64Bits((double)result)).IsEqualTo(bits ^ long.MinValue);
        await Assert.That(BitConverter.DoubleToInt64Bits((double)SqlMath.Negate(result)!)).IsEqualTo(bits);
    }

    /// <summary>Preserves SQL null rather than manufacturing a floating zero.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task NullPropagation() => await Assert.That(SqlMath.Negate(null)).IsNull();
}
