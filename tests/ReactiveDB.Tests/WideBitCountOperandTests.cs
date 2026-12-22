// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks extended integer shift counts for packed bits and ordinary integers.</summary>
public sealed class WideBitCountOperandTests
{
    /// <summary>Width of the integer input used in boundary tests.</summary>
    private const int IntegerWidth = 32;

    /// <summary>Bit position beyond both fixed-width integer types.</summary>
    private const int HugeBit = 200;

    /// <summary>Original integer value.</summary>
    private const int Input = 4;

    /// <summary>Result of shifting the input left by one.</summary>
    private const int ShiftedLeft = 8;

    /// <summary>Result of shifting the input right by one.</summary>
    private const int ShiftedRight = 2;

    /// <summary>Digits after shifting the sample by one.</summary>
    private const string ShiftedBits = "01010";

    /// <summary>Zero-filled sample digits.</summary>
    private const string ClearedBits = "00000";

    /// <summary>Checks packed shifts without narrowing extended counts.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PackedBitsAcceptExtendedCounts()
    {
        var bits = BitString.Parse("10101");
        object[] ones = [UInt128.One, System.Numerics.BigInteger.One];
        foreach (var count in ones)
        {
            await Assert.That(SqlBits.Binary(bits, count, "<<")).IsEqualTo(BitString.Parse(ShiftedBits));
            await Assert.That(SqlBits.Binary(bits, count, ">>")).IsEqualTo(BitString.Parse(ShiftedBits));
        }

        object[] large = [UInt128.MaxValue, System.Numerics.BigInteger.One << HugeBit];
        foreach (var count in large)
        {
            foreach (var operation in new[] { "<<", ">>" })
            {
                await Assert.That(SqlBits.Binary(bits, count, operation)).IsEqualTo(BitString.Parse(ClearedBits));
            }
        }

        foreach (var operation in new[] { "<<", ">>" })
        {
            await Assert.That(() => SqlBits.Binary(bits, System.Numerics.BigInteger.MinusOne, operation)).Throws<FormatException>();
        }
    }

    /// <summary>Checks integer shifts retain the ordinary left operand's width.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task IntegerShiftsRetainLeftWidth()
    {
        object[] ones = [UInt128.One, System.Numerics.BigInteger.One];
        foreach (var count in ones)
        {
            await Assert.That(SqlBits.Binary(Input, count, "<<")).IsEqualTo(ShiftedLeft);
            await Assert.That(SqlBits.Binary(Input, count, ">>")).IsEqualTo(ShiftedRight);
            await Assert.That(SqlBits.Binary((byte)Input, count, "<<")).IsEqualTo((byte)ShiftedLeft);
            await Assert.That(() => SqlBits.Binary(int.MaxValue, count, "<<")).Throws<OverflowException>();
        }

        object[] large = [UInt128.MaxValue, System.Numerics.BigInteger.One << HugeBit, (UInt128)IntegerWidth, new System.Numerics.BigInteger(IntegerWidth)];
        foreach (var count in large)
        {
            await Assert.That(SqlBits.Binary(-1, count, ">>")).IsEqualTo(0);
            await Assert.That(() => SqlBits.Binary(1, count, "<<")).Throws<OverflowException>();
            await Assert.That(SqlBits.Binary(0, count, "<<")).IsEqualTo(0);
        }

        var negative = System.Numerics.BigInteger.MinusOne;
        await Assert.That(SqlBits.Binary(1, negative, ">>")).IsEqualTo(0);
        await Assert.That(() => SqlBits.Binary(1, negative, "<<")).Throws<OverflowException>();
    }

    /// <summary>Checks extended counts through SQL binding and evaluation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SqlExtendedCounts()
    {
        const string huge = "340282366920938463463374607431768211455";
        const string bigger = "340282366920938463463374607431768211456";
        await GroupingAssertions.CheckAsync(
            "SELECT CAST('10101' AS BIT) << CAST(1 AS UHUGEINT), CAST('10101' AS BIT) >> CAST(1 AS BIGNUM), "
            + $"CAST('10101' AS BIT) << CAST('{huge}' AS UHUGEINT), CAST('10101' AS BIT) >> CAST('{bigger}' AS BIGNUM), "
            + "CAST(4 AS INTEGER) << CAST(1 AS UHUGEINT), CAST(4 AS INTEGER) >> CAST(1 AS BIGNUM), "
            + $"-1 >> CAST('{huge}' AS UHUGEINT), 1 >> CAST('-1' AS BIGNUM)",
            [[BitString.Parse(ShiftedBits), BitString.Parse(ShiftedBits), BitString.Parse(ClearedBits), BitString.Parse(ClearedBits), ShiftedLeft, ShiftedRight, 0, 0]]);
    }

    /// <summary>Checks invalid extended counts and overflow through SQL.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SqlInvalidCountsAndOverflow()
    {
        var snapshot = new Database().Current;
        foreach (var operation in new[] { "<<", ">>" })
        {
            var sql = $"SELECT CAST('10101' AS BIT) {operation} CAST('-1' AS BIGNUM)";
            await Assert.That(async () => await snapshot.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        }

        foreach (var expression in new[]
        {
            "1 << CAST('-1' AS BIGNUM)",
            "2147483647 << CAST(1 AS UHUGEINT)",
            "1 << CAST('340282366920938463463374607431768211456' AS BIGNUM)",
        })
        {
            await Assert.That(async () => await snapshot.QuerySql($"SELECT {expression}", CancellationToken.None).ToArrayAsync()).Throws<OverflowException>();
        }
    }
}
