// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB.Tests;

/// <summary>Verifies wide integer bit operations reject incompatible operands.</summary>
public sealed class WideBitInvalidTests
{
    /// <summary>A fractional value that cannot be treated as an integer operand.</summary>
    private const decimal Fraction = 1.5M;

    /// <summary>A fractional single precision operand.</summary>
    private const float SingleFraction = 1.5F;

    /// <summary>A fractional double precision operand.</summary>
    private const double DoubleFraction = 1.5D;

    /// <summary>Checks incompatible scalar types in both operand positions.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Binary_WideAndIncompatibleScalar_ThrowsFormatException()
    {
        object[] wideValues = [BigInteger.One, UInt128.One];
        object[] invalidValues = ["1", Fraction, SingleFraction, DoubleFraction, true];
        foreach (var wide in wideValues)
        {
            foreach (var invalid in invalidValues)
            {
                foreach (var operation in new[] { "&", "|", "xor" })
                {
                    await Assert.That(() => SqlBits.Binary(wide, invalid, operation)).Throws<FormatException>();
                    await Assert.That(() => SqlBits.Binary(invalid, wide, operation)).Throws<FormatException>();
                }
            }
        }
    }

    /// <summary>Rejects mixed packed and integer operands while allowing packed values to use wide shift counts.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Binary_PackedAndWideOperands_RequiresMatchingTypesExceptShiftCount()
    {
        var bits = BitString.Parse("1010");
        foreach (var wide in new object[] { BigInteger.One, UInt128.One })
        {
            foreach (var operation in new[] { "&", "|", "xor" })
            {
                await Assert.That(() => SqlBits.Binary(wide, bits, operation)).Throws<FormatException>();
                await Assert.That(() => SqlBits.Binary(bits, wide, operation)).Throws<FormatException>();
            }

            foreach (var operation in new[] { "<<", ">>" })
            {
                await Assert.That(() => SqlBits.Binary(wide, bits, operation)).Throws<FormatException>();
            }

            await Assert.That(SqlBits.Binary(bits, wide, "<<")).IsEqualTo(BitString.Parse("0100"));
            await Assert.That(SqlBits.Binary(bits, wide, ">>")).IsEqualTo(BitString.Parse("0101"));
        }
    }

    /// <summary>Rejects unsupported shift counts instead of converting them to integers.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Binary_WideShiftWithInvalidCount_ThrowsFormatException()
    {
        object[] invalidCounts = ["1", Fraction, SingleFraction, DoubleFraction, true, BitString.Parse("1")];
        foreach (var wide in new object[] { BigInteger.One, UInt128.One })
        {
            foreach (var invalid in invalidCounts)
            {
                foreach (var operation in new[] { "<<", ">>" })
                {
                    await Assert.That(() => SqlBits.Binary(wide, invalid, operation)).Throws<FormatException>();
                }
            }
        }
    }

    /// <summary>Propagates null before validating either operand.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Binary_NullOperand_ReturnsNull()
    {
        object[] values = [BigInteger.One, UInt128.One, BitString.Parse("1"), "invalid"];
        foreach (var operation in new[] { "&", "|", "xor", "<<", ">>" })
        {
            await Assert.That(SqlBits.Binary(null, null, operation)).IsNull();
            foreach (var value in values)
            {
                await Assert.That(SqlBits.Binary(null, value, operation)).IsNull();
                await Assert.That(SqlBits.Binary(value, null, operation)).IsNull();
            }
        }
    }
}
