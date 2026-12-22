// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB.Tests;

/// <summary>Checks unsigned 128-bit shift values, carriers and bounds.</summary>
public sealed class WideBitUnsignedShiftTests
{
    /// <summary>The bit width of the unsigned carrier.</summary>
    private const int Width = 128;

    /// <summary>The position of the highest bit.</summary>
    private const int TopBit = Width - 1;

    /// <summary>The largest unsigned 128-bit value in decimal.</summary>
    private const string Maximum = "340282366920938463463374607431768211455";

    /// <summary>A count exceeding the unsigned 128-bit range.</summary>
    private const string Huge = "340282366920938463463374607431768211456";

    /// <summary>Checks valid shifts for signed, unsigned wide and arbitrary precision counts.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DirectShiftsPreserveUnsignedCarrier()
    {
        foreach (var count in new object[] { TopBit, (UInt128)TopBit, new BigInteger(TopBit) })
        {
            var top = SqlBits.Binary(UInt128.One, count, "<<");
            await Assert.That(top).IsTypeOf<UInt128>();
            await Assert.That(top).IsEqualTo((object)(UInt128.One << TopBit));
            var low = SqlBits.Binary(UInt128.MaxValue, count, ">>");
            await Assert.That(low).IsTypeOf<UInt128>();
            await Assert.That(low).IsEqualTo((object)UInt128.One);
        }
    }

    /// <summary>Checks overflow and clearing without narrowing counts.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DirectShiftBoundaries()
    {
        var huge = BigInteger.One << Width;
        foreach (var count in new object[] { Width, (UInt128)Width, UInt128.MaxValue, new BigInteger(Width), huge })
        {
            await Assert.That(() => SqlBits.Binary(UInt128.One, count, "<<")).Throws<OverflowException>();
            await Assert.That(SqlBits.Binary(UInt128.Zero, count, "<<")).IsEqualTo((object)UInt128.Zero);
            await Assert.That(SqlBits.Binary(UInt128.MaxValue, count, ">>")).IsEqualTo((object)UInt128.Zero);
        }

        foreach (var count in new object[] { -1, -BigInteger.One })
        {
            await Assert.That(() => SqlBits.Binary(UInt128.One, count, "<<")).Throws<OverflowException>();
            await Assert.That(SqlBits.Binary(UInt128.MaxValue, count, ">>")).IsEqualTo((object)UInt128.Zero);
        }

        await Assert.That(static () => SqlBits.Binary(UInt128.One << TopBit, 1, "<<")).Throws<OverflowException>();
        await Assert.That(static () => SqlBits.Binary(UInt128.MaxValue, 1, "<<")).Throws<OverflowException>();
    }

    /// <summary>Checks SQL shifts and the resulting unsigned carrier.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SqlShiftsPreserveUnsignedCarrier()
    {
        const string sql = "SELECT 1::UHUGEINT << 127, 1::UHUGEINT << 127::UHUGEINT, 1::UHUGEINT << 127::BIGNUM, "
            + $"'{Maximum}'::UHUGEINT >> 127, '{Maximum}'::UHUGEINT >> 127::UHUGEINT, '{Maximum}'::UHUGEINT >> 127::BIGNUM";
        var top = UInt128.One << TopBit;
        await GroupingAssertions.CheckAsync(sql, [[top, top, top, UInt128.One, UInt128.One, UInt128.One]]);
        var row = await new Database().Current.QuerySql("SELECT 1::UHUGEINT << 127 AS result", CancellationToken.None).SingleAsync();
        await Assert.That(row["result"]).IsTypeOf<UInt128>();
    }

    /// <summary>Checks SQL counts at and beyond the carrier width, including negative counts.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SqlShiftBoundaries()
    {
        var counts = new[] { "128", "128::UHUGEINT", $"'{Maximum}'::UHUGEINT", "128::BIGNUM", $"'{Huge}'::BIGNUM" };
        foreach (var count in counts)
        {
            await Assert.That(async () => await new Database().Current.QuerySql($"SELECT 1::UHUGEINT << {count}", CancellationToken.None).SingleAsync()).Throws<OverflowException>();
            await GroupingAssertions.CheckAsync($"SELECT 0::UHUGEINT << {count}, '{Maximum}'::UHUGEINT >> {count}", [[UInt128.Zero, UInt128.Zero]]);
        }

        foreach (var count in new[] { "-1", "(-1)::BIGNUM" })
        {
            await Assert.That(async () => await new Database().Current.QuerySql($"SELECT 1::UHUGEINT << {count}", CancellationToken.None).SingleAsync()).Throws<OverflowException>();
            await GroupingAssertions.CheckAsync($"SELECT '{Maximum}'::UHUGEINT >> {count}", [[UInt128.Zero]]);
        }

        await Assert.That(static async () => await new Database().Current.QuerySql("SELECT (1::UHUGEINT << 127) << 1", CancellationToken.None).SingleAsync()).Throws<OverflowException>();
        await Assert.That(static async () => await new Database().Current.QuerySql($"SELECT '{Maximum}'::UHUGEINT << 1", CancellationToken.None).SingleAsync()).Throws<OverflowException>();
    }
}
