// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB.Tests;

/// <summary>Exercises input and computed magnitude limits and mixed domains.</summary>
public sealed class SqlExtendedIntegerBoundaryTests
{
    /// <summary>Checks the same digit ceiling for input, signed values, addition and multiplication.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Magnitudes()
    {
        const int radix = 10;
        var maximum = new string('9', SqlBigNumber.MaximumDigits);
        var bound = BigInteger.Pow(radix, SqlBigNumber.MaximumDigits);
        var largest = bound - BigInteger.One;
        await Assert.That(SqlBigNumber.Cast(maximum)).IsEqualTo(largest);
        await Assert.That(SqlBigNumber.Cast($"-{maximum}")).IsEqualTo(-largest);
        await Assert.That(SqlBigNumber.Cast($"+1{maximum}")).IsNull();
        await Assert.That(SqlBigNumber.Cast(string.Empty)).IsNull();
        await Assert.That(SqlBigNumber.Cast(largest)).IsEqualTo(largest);
        await Assert.That(SqlBigNumber.Cast(bound)).IsNull();
        await Assert.That(SqlBigNumber.Cast(bound * radix)).IsNull();
        await Assert.That(() => SqlBigNumber.Binary(largest, BigInteger.One, "+")).Throws<OverflowException>();
        await Assert.That(() => SqlBigNumber.Binary(-largest, radix, "*")).Throws<OverflowException>();
    }

    /// <summary>Checks typed scalar conversions without a string or decimal intermediate.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Casts()
    {
        const string wide = "UINT128";
        const string big = "BIGNUM";
        const int two = 2;
        const int coefficient = 15;
        const double midpoint = 1.5;
        const decimal fixedMidpoint = 1.5M;
        var number = new BigInteger(two);
        await Assert.That(SqlBigNumber.Cast((Int128)two)).IsEqualTo(number);
        await Assert.That(SqlBigNumber.Cast(true)).IsEqualTo(BigInteger.One);
        await Assert.That(SqlBigNumber.Cast(Guid.Empty)).IsNull();
        await Assert.That(SqlBigNumber.Cast(double.NaN)).IsNull();
        await Assert.That(SqlBigNumber.Cast(midpoint)).IsEqualTo(number);
        await Assert.That(SqlBigNumber.Cast(fixedMidpoint)).IsEqualTo(number);
        await Assert.That(SqlBigNumber.Cast(new ExactDecimal(coefficient, 1))).IsEqualTo(number);
        var narrow = SqlCast.Resolve("BIGINT");
        await Assert.That(narrow((UInt128)long.MaxValue)).IsEqualTo(long.MaxValue);
        await Assert.That(narrow((UInt128)long.MaxValue + UInt128.One)).IsNull();
        await Assert.That(SqlCast.Resolve(wide)(-1D)).IsNull();
        await Assert.That(SqlCast.Resolve(wide)(double.PositiveInfinity)).IsNull();
        await Assert.That(SqlCast.Resolve(wide)(1D)).IsEqualTo(UInt128.One);
        await Assert.That(SqlCast.Resolve(big)(UInt128.MaxValue)).IsEqualTo((BigInteger)UInt128.MaxValue);
        await Assert.That(SqlCast.Resolve("DOUBLE")(number)).IsEqualTo((double)two);
        await Assert.That(SqlCast.Resolve("DOUBLE")(UInt128.One)).IsEqualTo(1D);
        await Assert.That((bool)SqlCast.Resolve("BOOLEAN")(number)!).IsTrue();
        await Assert.That((bool)SqlCast.Resolve("BOOLEAN")(UInt128.Zero)!).IsFalse();
    }

    /// <summary>Checks exact arithmetic, floating division and unsigned overflow.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Operators()
    {
        var zero = UInt128.Zero;
        var one = UInt128.One;
        var big = BigInteger.One;
        await Assert.That(SqlMath.Binary(one, one, "*")).IsEqualTo(one);
        await Assert.That(SqlMath.Binary(one, one, "//")).IsEqualTo(one);
        await Assert.That(SqlMath.Binary(one, one, "%")).IsEqualTo(zero);
        await Assert.That(SqlMath.Binary(one, zero, "%")).IsNull();
        await Assert.That(SqlMath.Binary(zero, one, "//")).IsEqualTo(zero);
        await Assert.That(SqlMath.Binary(big, one, "/")).IsEqualTo(1D);
        await Assert.That(SqlMath.Binary(big, 0D, "+")).IsEqualTo(1D);
        await Assert.That(SqlMath.Binary(1F, zero, "+")).IsEqualTo(1D);
        await Assert.That(SqlMath.Binary(big, 1M, "//")).IsEqualTo(1D);
        await Assert.That(SqlMath.Binary(0M, one, "+")).IsEqualTo(1M);
        await Assert.That(SqlMath.Binary(one, big, "+")).IsEqualTo(big + big);
        await Assert.That(() => SqlMath.Binary(zero, one, "-")).Throws<OverflowException>();
        await Assert.That(() => SqlMath.Binary(UInt128.MaxValue, one, "+")).Throws<OverflowException>();
    }

    /// <summary>Accumulates totals above the unsigned range and expires a sliding frame.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SumAndWindow()
    {
        const int width = 128;
        const int count = 2;
        var beyond = BigInteger.One << width;
        var snapshot = new Database().Current;
        const string query = "SELECT sum(v) AS total, avg(v) AS mean FROM (VALUES ('340282366920938463463374607431768211455'::UHUGEINT),(1::UHUGEINT)) t(v)";
        var row = await snapshot.QuerySql(query, CancellationToken.None).SingleAsync();
        await Assert.That(row["total"]).IsEqualTo(beyond);
        await Assert.That(row["mean"]).IsEqualTo(Math.ScaleB(1, width - 1));
        var sum = default(SqlSum);
        sum.Add(UInt128.MaxValue, false);
        var second = default(SqlSum);
        second.Add(BigInteger.One, false);
        sum.Merge(second);
        await Assert.That(sum.Value).IsEqualTo(beyond);
        await Assert.That(sum.Average(count)).IsEqualTo(Math.ScaleB(1, width - 1));
        sum.Add(UInt128.MaxValue, true);
        await Assert.That(sum.Value).IsEqualTo(BigInteger.One);
        const decimal half = 0.5M;
        sum.Add(half, false);
        await Assert.That(sum.Value).IsEqualTo(1M + half);
        sum.Add(BigInteger.One, true);
        await Assert.That(sum.Value).IsEqualTo(half);
    }
}
