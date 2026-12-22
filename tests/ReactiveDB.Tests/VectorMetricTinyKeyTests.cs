// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB.Tests;

/// <summary>Checks numeric keys retain distinctions below decimal's fractional range.</summary>
public sealed class VectorMetricTinyKeyTests
{
    /// <summary>Orders tiny values against each other and all numeric key domains in both directions.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TinyValuesCompareWithoutRoundingToZero()
    {
        const int scale = 38;
        (object Lower, object Higher)[] pairs =
        [
            (-1e-300, 0D),
            (0D, 1e-300),
            (1e-300, 2e-300),
            (-2e-300, -1e-300),
            (0D, float.Epsilon),
            (-(double)float.Epsilon, 0D),
            (BigInteger.Zero, 1e-300),
            (-1e-300, BigInteger.Zero),
            (1e-300, BigInteger.One),
            (UInt128.Zero, 1e-300),
            (-1e-300, UInt128.Zero),
            (1e-300, UInt128.One),
            (1e-300, new ExactDecimal(1, scale)),
            (new ExactDecimal(-1, scale), -1e-300),
            (-1e-300, new ExactDecimal(1, scale)),
            (new ExactDecimal(-1, scale), 1e-300),
            (1e-300, double.NaN),
            (double.PositiveInfinity, double.NaN),
        ];
        foreach (var (lower, higher) in pairs)
        {
            await Assert.That(Math.Sign(SqlNumericKeys.Compare(lower, higher))).IsEqualTo(-1);
            await Assert.That(Math.Sign(SqlNumericKeys.Compare(higher, lower))).IsEqualTo(1);
        }
    }

    /// <summary>Equivalent values share comparison, hash, and fingerprint across numeric representations.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EquivalentKeysShareHashesAndFingerprints()
    {
        const int scale = 38;
        object[][] groups =
        [
            [float.Epsilon, (double)float.Epsilon],
            [-float.Epsilon, -(double)float.Epsilon],
            [0D, -0D, 0, BigInteger.Zero, UInt128.Zero, new ExactDecimal(0, scale)],
            [float.NaN, double.NaN],
        ];
        foreach (var group in groups)
        {
            foreach (var value in group)
            {
                await Assert.That(SqlNumericKeys.Compare(group[0], value)).IsEqualTo(0);
                await Assert.That(SqlNumericKeys.Compare(value, group[0])).IsEqualTo(0);
                await Assert.That(SqlNumericKeys.Hash(value)).IsEqualTo(SqlNumericKeys.Hash(group[0]));
                await Assert.That(SqlNumericKeys.Fingerprint(value)).IsEqualTo(SqlNumericKeys.Fingerprint(group[0]));
            }
        }
    }
}
