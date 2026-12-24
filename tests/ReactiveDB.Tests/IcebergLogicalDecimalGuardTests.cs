// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB.Tests;

/// <summary>Checks equality-delete logical decimal bounds and zero normalization.</summary>
public sealed class IcebergLogicalDecimalGuardTests
{
    /// <summary>The maximum supported decimal scale and precision.</summary>
    private const int MaximumScale = 38;

    /// <summary>First coefficient outside the supported decimal precision.</summary>
    private static readonly BigInteger MagnitudeLimit = BigInteger.Pow(10, MaximumScale);

    /// <summary>Rejects scales outside the supported range for either logical representation.</summary>
    /// <param name="scale">The invalid scale.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(-1)]
    [Arguments(39)]
    [Arguments(int.MinValue)]
    [Arguments(int.MaxValue)]
    public async Task InvalidScalesAreRejected(int scale)
    {
        await Assert.That(() => new IcebergEqualityKey([new AvroDecimal(BigInteger.Zero, scale)])).Throws<FormatException>();
        await Assert.That(() => new IcebergEqualityKey([new OrcDecimal(BigInteger.Zero, scale)])).Throws<FormatException>();
    }

    /// <summary>Rejects both signs at the precision limit and values beyond Int128.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExcessiveCoefficientsAreRejected()
    {
        const int multiplier = 100;
        var beyondInt128 = MagnitudeLimit * multiplier;
        BigInteger[] values = [MagnitudeLimit, -MagnitudeLimit, beyondInt128, -beyondInt128];
        foreach (var value in values)
        {
            await Assert.That(() => new IcebergEqualityKey([new AvroDecimal(value, 0)])).Throws<FormatException>();
            await Assert.That(() => new IcebergEqualityKey([new OrcDecimal(value, 0)])).Throws<FormatException>();
        }
    }

    /// <summary>Accepts scale 38 and coefficients just inside the precision limit.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MaximumScaleAndPrecisionAreValid()
    {
        var maximum = MagnitudeLimit - BigInteger.One;
        BigInteger[] values = [maximum, -maximum, BigInteger.One];
        foreach (var value in values)
        {
            var avro = new IcebergEqualityKey([new AvroDecimal(value, MaximumScale)]);
            var orc = new IcebergEqualityKey([new OrcDecimal(value, MaximumScale)]);
            await Assert.That(avro.Equals(orc)).IsTrue();
            await Assert.That(avro.GetHashCode()).IsEqualTo(orc.GetHashCode());
        }
    }

    /// <summary>Compares signed decimal zero with logical zeros regardless of scale.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NegativeDecimalZeroIsNormalized()
    {
        const byte scale = 2;
        var negativeZero = new decimal(0, 0, 0, true, scale);
        var decimalKey = new IcebergEqualityKey([negativeZero]);
        var avroKey = new IcebergEqualityKey([new AvroDecimal(BigInteger.Zero, MaximumScale)]);
        var orcKey = new IcebergEqualityKey([new OrcDecimal(BigInteger.Zero, 0)]);
        await Assert.That(decimalKey.Equals(avroKey)).IsTrue();
        await Assert.That(decimalKey.Equals(orcKey)).IsTrue();
        await Assert.That(decimalKey.GetHashCode()).IsEqualTo(avroKey.GetHashCode());
        await Assert.That(decimalKey.GetHashCode()).IsEqualTo(orcKey.GetHashCode());
    }
}
