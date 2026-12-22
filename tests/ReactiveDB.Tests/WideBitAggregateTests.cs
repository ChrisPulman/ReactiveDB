// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB.Tests;

/// <summary>Checks extended integer bit reduction state and promotion.</summary>
public sealed class WideBitAggregateTests
{
    /// <summary>Exclusive-or operation.</summary>
    private const string XorOperation = "BIT_XOR";

    /// <summary>Preserves the unsigned wide type across multiple reductions.</summary>
    /// <param name="operation">The bit operation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("BIT_AND")]
    [Arguments("BIT_OR")]
    [Arguments(XorOperation)]
    public async Task UnsignedWideReduction(string operation)
    {
        const int firstBits = 15;
        const int secondBits = 10;
        const int thirdBits = 12;
        var first = (UInt128.One << 127) | firstBits;
        var second = (UInt128.One << 127) | secondBits;
        var third = (UInt128.One << 100) | thirdBits;
        var aggregate = new SqlBitAggregate(first);
        aggregate.Add(second, operation);
        aggregate.Add(third, operation);
        var expected = Apply(Apply((BigInteger)first, (BigInteger)second, operation), (BigInteger)third, operation);
        await Assert.That(aggregate.Result.GetType()).IsEqualTo(typeof(UInt128));
        await Assert.That((BigInteger)(UInt128)aggregate.Result).IsEqualTo(expected);
    }

    /// <summary>Preserves arbitrary precision and sign across multiple reductions.</summary>
    /// <param name="operation">The bit operation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("BIT_AND")]
    [Arguments("BIT_OR")]
    [Arguments(XorOperation)]
    public async Task BigIntegerReduction(string operation)
    {
        const int firstBits = 15;
        const int secondBits = 10;
        const int thirdValue = -12;
        var first = -(BigInteger.One << 200) + firstBits;
        var second = (BigInteger.One << 180) + secondBits;
        var third = new BigInteger(thirdValue);
        var aggregate = new SqlBitAggregate(first);
        aggregate.Add(second, operation);
        aggregate.Add(third, operation);
        var expected = Apply(Apply(first, second, operation), third, operation);
        await Assert.That(aggregate.Result.GetType()).IsEqualTo(typeof(BigInteger));
        await Assert.That((BigInteger)aggregate.Result).IsEqualTo(expected);
    }

    /// <summary>Retains the unsigned carrier when combining narrow and wide unsigned values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MixedUnsignedCarriers()
    {
        var high = UInt128.MaxValue - 1;
        var narrowFirst = new SqlBitAggregate(1U);
        narrowFirst.Add(high, "BIT_OR");
        var wideFirst = new SqlBitAggregate(high);
        wideFirst.Add(1UL, "BIT_OR");
        foreach (var aggregate in new[] { narrowFirst, wideFirst })
        {
            await Assert.That(aggregate.Result).IsEqualTo((object)UInt128.MaxValue);
            aggregate.Add(high, XorOperation);
            await Assert.That(aggregate.Result).IsEqualTo((object)UInt128.One);
        }
    }

    /// <summary>Promotes the accumulated value when ordinary and extended values meet in either order.</summary>
    /// <param name="operation">The bit operation.</param>
    /// <param name="unsigned">Whether the extended value is unsigned.</param>
    /// <param name="extendedFirst">Whether the extended value starts the reduction.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("BIT_AND", false, false)]
    [Arguments("BIT_OR", false, false)]
    [Arguments(XorOperation, false, false)]
    [Arguments("BIT_AND", false, true)]
    [Arguments("BIT_OR", false, true)]
    [Arguments(XorOperation, false, true)]
    [Arguments("BIT_AND", true, false)]
    [Arguments("BIT_OR", true, false)]
    [Arguments(XorOperation, true, false)]
    [Arguments("BIT_AND", true, true)]
    [Arguments("BIT_OR", true, true)]
    [Arguments(XorOperation, true, true)]
    public async Task MixedSignedAndExtendedReduction(string operation, bool unsigned, bool extendedFirst)
    {
        const int wideBits = 12;
        const int firstSigned = -15;
        const int secondSigned = 10;
        const int finalSigned = -7;
        var wide = (UInt128.One << 100) | wideBits;
        var extended = unsigned ? (object)wide : (BigInteger.One << 200) + wideBits;
        var extendedNumber = unsigned ? (BigInteger)wide : (BigInteger)extended;
        var aggregate = new SqlBitAggregate(extendedFirst ? extended : firstSigned);
        aggregate.Add(extendedFirst ? firstSigned : secondSigned, operation);
        aggregate.Add(extendedFirst ? secondSigned : extended, operation);
        aggregate.Add(finalSigned, operation);
        var expected = extendedFirst
            ? Apply(Apply(Apply(extendedNumber, firstSigned, operation), secondSigned, operation), finalSigned, operation)
            : Apply(Apply(Apply(firstSigned, secondSigned, operation), extendedNumber, operation), finalSigned, operation);
        await Assert.That(aggregate.Result.GetType()).IsEqualTo(typeof(BigInteger));
        await Assert.That((BigInteger)aggregate.Result).IsEqualTo(expected);
    }

    /// <summary>Rejects packed and noninteger inputs without changing extended accumulators.</summary>
    /// <param name="operation">The bit operation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("BIT_AND")]
    [Arguments("BIT_OR")]
    [Arguments(XorOperation)]
    public async Task InvalidInputsPreserveState(string operation)
    {
        const double fractional = 1.5;
        object[] numbers = [UInt128.One << 100, BigInteger.One << 200];
        object[] invalid = [fractional, 1.5M, "1", BitString.Parse("1")];
        foreach (var number in numbers)
        {
            var aggregate = new SqlBitAggregate(number);
            foreach (var value in invalid)
            {
                await Assert.That(() => aggregate.Add(value, operation)).Throws<FormatException>();
                await Assert.That(aggregate.Result).IsEqualTo(number);
            }

            var packed = new SqlBitAggregate(BitString.Parse("1"));
            await Assert.That(() => packed.Add(number, operation)).Throws<FormatException>();
            await Assert.That(packed.Result).IsEqualTo(BitString.Parse("1"));
        }

        await Assert.That(static () => new SqlBitAggregate(fractional)).Throws<FormatException>();
    }

    /// <summary>Calculates a reference result using arbitrary precision integer operations.</summary>
    /// <param name="left">First integer.</param>
    /// <param name="right">Second integer.</param>
    /// <param name="operation">The bit operation.</param>
    /// <returns>The reduced integer.</returns>
    private static BigInteger Apply(BigInteger left, BigInteger right, string operation) => operation switch
    {
        "BIT_AND" => left & right,
        "BIT_OR" => left | right,
        _ => left ^ right,
    };
}
