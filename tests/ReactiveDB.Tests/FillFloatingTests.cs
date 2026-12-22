// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks floating-point sample interpolation at numerical boundaries.</summary>
public sealed class FillFloatingTests
{
    /// <summary>Interpolates large finite samples without overflowing intermediate values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LargeFiniteSamples()
    {
        const double half = 0.5;
        await Assert.That(FillProbe.Mid(-double.MaxValue, double.MaxValue)).IsEqualTo((object)0D);
        await Assert.That(FillProbe.Mid(0D, double.MaxValue)).IsEqualTo((object)(double.MaxValue * half));
        await Assert.That(FillProbe.Mid(double.MaxValue, double.MaxValue)).IsEqualTo((object)double.MaxValue);
        await Assert.That(FillProbe.Mid(-float.MaxValue, float.MaxValue)).IsEqualTo((object)0F);
        await Assert.That(FillProbe.Mid(float.MaxValue, float.MaxValue)).IsEqualTo((object)float.MaxValue);
    }

    /// <summary>Retains representable subnormal samples when interpolating.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TinyFiniteSamples()
    {
        const int two = 2;
        await Assert.That(FillProbe.Mid(0D, double.Epsilon * two)).IsEqualTo((object)double.Epsilon);
        await Assert.That(FillProbe.Mid(0F, float.Epsilon * two)).IsEqualTo((object)float.Epsilon);
    }

    /// <summary>Leaves missing samples unfilled when either anchor is non-finite.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NonFiniteSamples()
    {
        object[] nonFinite =
        [
            double.NaN, double.PositiveInfinity, double.NegativeInfinity,
            float.NaN, float.PositiveInfinity, float.NegativeInfinity,
        ];
        foreach (var anchor in nonFinite)
        {
            var zero = anchor is float ? (object)0F : 0D;
            await Assert.That(FillProbe.Mid(anchor, zero)).IsNull();
            await Assert.That(FillProbe.Mid(zero, anchor)).IsNull();
            await Assert.That(FillProbe.Mid(anchor, anchor)).IsNull();
        }
    }
}
