// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB.Tests;

/// <summary>Checks interpolation and extrapolation of wide integer samples.</summary>
public sealed class FillWideValueTests
{
    /// <summary>Interpolates wide integer samples beyond the decimal range without losing their types.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InterpolatesWideValues()
    {
        const int two = 2;
        const int four = 4;
        const int radix = 10;
        const int exponent = 50;
        var big = BigInteger.Pow(radix, exponent);
        var signed = Int128.MaxValue - four;
        var unsigned = UInt128.MaxValue - four;
        await Assert.That(FillProbe.Mid(big, big + four)).IsEqualTo((object)(big + two));
        await Assert.That(FillProbe.Mid(signed, signed + four)).IsEqualTo((object)(signed + two));
        await Assert.That(FillProbe.Mid(unsigned, unsigned + four)).IsEqualTo((object)(unsigned + two));
    }

    /// <summary>Extrapolates wide samples and returns null when a bounded result overflows.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExtrapolatesWideValuesAndHandlesOverflow()
    {
        const int two = 2;
        const int four = 4;
        const int position = 2;
        object?[] axis = [0, 1, two];
        const int radix = 10;
        const int exponent = 50;
        var big = BigInteger.Pow(radix, exponent);
        var signed = Int128.MaxValue - four;
        var unsigned = UInt128.MaxValue - four;
        await Assert.That(FillProbe.At(axis, [big, big + two, null], position)).IsEqualTo((object)(big + four));
        await Assert.That(FillProbe.At(axis, [signed, signed + two, null], position)).IsEqualTo((object)(signed + four));
        await Assert.That(FillProbe.At(axis, [unsigned, unsigned + two, null], position)).IsEqualTo((object)(unsigned + four));
        await Assert.That(FillProbe.At(axis, [Int128.MaxValue - two, Int128.MaxValue, null], position)).IsNull();
        await Assert.That(FillProbe.At(axis, [UInt128.MaxValue - two, UInt128.MaxValue, null], position)).IsNull();
        await Assert.That(FillProbe.At(axis, [null, UInt128.Zero, (UInt128)two], 0)).IsNull();
    }

    /// <summary>Accepts wide integer coordinates that are representable as decimal.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InterpolatesWithWideCoordinates()
    {
        const int two = 2;
        const int ten = 10;
        const int twenty = 20;
        const int thirty = 30;
        object?[] samples = [ten, null, thirty];
        object?[][] axes =
        [
            [(Int128)0, (Int128)1, (Int128)two],
            [(UInt128)0, (UInt128)1, (UInt128)two],
            [BigInteger.Zero, BigInteger.One, new BigInteger(two)],
        ];
        foreach (var axis in axes)
        {
            await Assert.That(FillProbe.At(axis, samples, 1)).IsEqualTo((object)twenty);
        }
    }
}
