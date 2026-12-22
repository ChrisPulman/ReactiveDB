// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB.Tests;

/// <summary>Checks arbitrary-precision integer shift behavior.</summary>
public sealed class WideBitBigShiftTests
{
    /// <summary>A shift that produces a value beyond fixed-width integers.</summary>
    private const int WideShift = 200;

    /// <summary>A negative operand used to verify arithmetic rounding.</summary>
    private const int NegativeOperand = -9;

    /// <summary>The count used for the arithmetic rounding case.</summary>
    private const int RoundingShift = 2;

    /// <summary>The arithmetic shift result for the negative operand.</summary>
    private const int NegativeShiftResult = -3;

    /// <summary>Checks exact and arithmetic shifts without narrowing the result.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task BinaryPreservesBigIntegerShifts()
    {
        var value = BigInteger.One << WideShift;
        await Assert.That(SqlBits.Binary(value, 1, "<<")).IsEqualTo((object)(value << 1));
        await Assert.That(SqlBits.Binary(-value - 1, 1, ">>")).IsEqualTo((object)((-value - 1) >> 1));
        await Assert.That(SqlBits.Binary(new BigInteger(NegativeOperand), new BigInteger(RoundingShift), ">>")).IsEqualTo((object)new BigInteger(NegativeShiftResult));
    }

    /// <summary>Checks negative and unbounded shift counts and the zero left-shift exception.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task BinaryHandlesInvalidAndHugeCounts()
    {
        object[] hugeCounts = [UInt128.MaxValue, BigInteger.One << WideShift];
        foreach (var count in hugeCounts)
        {
            await Assert.That(() => SqlBits.Binary(BigInteger.One, count, "<<")).Throws<OverflowException>();
            await Assert.That(SqlBits.Binary(BigInteger.Zero, count, "<<")).IsEqualTo((object)BigInteger.Zero);
            await Assert.That(SqlBits.Binary(BigInteger.One, count, ">>")).IsEqualTo((object)BigInteger.Zero);
            await Assert.That(SqlBits.Binary(BigInteger.MinusOne, count, ">>")).IsEqualTo((object)BigInteger.MinusOne);
        }

        await Assert.That(static () => SqlBits.Binary(BigInteger.MinusOne, 0, "<<")).Throws<OverflowException>();
        await Assert.That(static () => SqlBits.Binary(BigInteger.Zero, BigInteger.MinusOne, "<<")).Throws<OverflowException>();
        await Assert.That(SqlBits.Binary(BigInteger.MinusOne, BigInteger.MinusOne, ">>")).IsEqualTo((object)BigInteger.Zero);
    }

    /// <summary>Checks SQL shifts preserve BIGNUM values and arithmetic sign extension.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SqlPreservesBigIntegerShifts()
    {
        const string value = "CAST('1606938044258990275541962092341162602522202993782792835301376' AS BIGNUM)";
        var wide = BigInteger.One << WideShift;
        var row = await new Database().Current.QuerySql(
            $"SELECT {value} << 1 AS l, (-{value} - 1) >> 1 AS r, (-9)::BIGNUM >> 2::BIGNUM AS n",
            CancellationToken.None).SingleAsync();
        await Assert.That(row["l"]).IsEqualTo((object)(wide << 1));
        await Assert.That(row["r"]).IsEqualTo((object)((-wide - 1) >> 1));
        await Assert.That(row["n"]).IsEqualTo((object)new BigInteger(NegativeShiftResult));
    }

    /// <summary>Checks SQL count boundaries for signed, unsigned and arbitrary-precision counts.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SqlHandlesInvalidAndHugeCounts()
    {
        const string unsignedCount = "CAST('340282366920938463463374607431768211455' AS UHUGEINT)";
        const string bigCount = "CAST('340282366920938463463374607431768211456' AS BIGNUM)";
        foreach (var count in new[] { unsignedCount, bigCount })
        {
            var row = await new Database().Current.QuerySql(
                $"SELECT 0::BIGNUM << {count} AS l, 1::BIGNUM >> {count} AS p, (-1)::BIGNUM >> {count} AS n",
                CancellationToken.None).SingleAsync();
            await Assert.That(row["l"]).IsEqualTo((object)BigInteger.Zero);
            await Assert.That(row["p"]).IsEqualTo((object)BigInteger.Zero);
            await Assert.That(row["n"]).IsEqualTo((object)BigInteger.MinusOne);
            await Assert.That(async () => await new Database().Current.QuerySql($"SELECT 1::BIGNUM << {count}", CancellationToken.None).SingleAsync()).Throws<OverflowException>();
        }

        var negative = await new Database().Current.QuerySql("SELECT (-1)::BIGNUM >> (-1)::BIGNUM AS n", CancellationToken.None).SingleAsync();
        await Assert.That(negative["n"]).IsEqualTo((object)BigInteger.Zero);
        foreach (var expression in new[] { "(-1)::BIGNUM << 0", "0::BIGNUM << (-1)::BIGNUM" })
        {
            await Assert.That(async () => await new Database().Current.QuerySql($"SELECT {expression}", CancellationToken.None).SingleAsync()).Throws<OverflowException>();
        }
    }
}
