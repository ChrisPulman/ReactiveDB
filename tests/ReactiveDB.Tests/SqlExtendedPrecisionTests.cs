// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Numerics;

namespace ReactiveDB.Tests;

/// <summary>Exercises exact rounding of extended-width SQL integers.</summary>
public sealed class SqlExtendedPrecisionTests
{
    /// <summary>A midpoint above the signed 128-bit range with an even retained digit.</summary>
    private const string UnsignedEven = "170141183460469231731687303715884105725";

    /// <summary>A midpoint above the signed 128-bit range with an odd retained digit.</summary>
    private const string UnsignedOdd = "170141183460469231731687303715884105735";

    /// <summary>A midpoint larger than an unsigned 128-bit integer.</summary>
    private const string BigEven = "10000000000000000000000000000000000000125";

    /// <summary>An odd-retained-digit midpoint larger than an unsigned 128-bit integer.</summary>
    private const string BigOdd = "10000000000000000000000000000000000000135";

    /// <summary>The maximum unsigned 128-bit integer.</summary>
    private const string UnsignedMax = "340282366920938463463374607431768211455";

    /// <summary>SQL name for the unsigned 128-bit result type.</summary>
    private const string UnsignedType = "UHUGEINT";

    /// <summary>SQL name for the arbitrary-width integer result type.</summary>
    private const string BigType = "BIGNUM";

    /// <summary>Verifies exact unsigned midpoints, truncation, aliases and result types.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UnsignedRoundingPreservesExactValues()
    {
        var even = UInt128.Parse(UnsignedEven, CultureInfo.InvariantCulture);
        var odd = UInt128.Parse(UnsignedOdd, CultureInfo.InvariantCulture);
        const int half = 5;
        await GroupingAssertions.CheckAsync(
            $"SELECT ROUND('{UnsignedEven}'::UHUGEINT,-1), TRUNC('{UnsignedEven}'::UHUGEINT,-1), "
            + $"ROUND_EVEN('{UnsignedEven}'::UHUGEINT,-1), ROUND_BANKERS('{UnsignedOdd}'::UHUGEINT,-1), ROUNDBANKERS('{UnsignedOdd}'::UHUGEINT,-1), "
            + $"typeof(ROUND('{UnsignedEven}'::UHUGEINT,-1)), typeof(TRUNC('{UnsignedEven}'::UHUGEINT,-1)), typeof(ROUND_EVEN('{UnsignedEven}'::UHUGEINT,-1))",
            [[even + half, even - half, even - half, odd + half, odd + half, UnsignedType, UnsignedType, UnsignedType]]);
    }

    /// <summary>Verifies big integer signs, exact ties and all rounding aliases.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task BigIntegerRoundingPreservesExactValues()
    {
        var even = BigInteger.Parse(BigEven, CultureInfo.InvariantCulture);
        var odd = BigInteger.Parse(BigOdd, CultureInfo.InvariantCulture);
        const int half = 5;
        await GroupingAssertions.CheckAsync(
            $"SELECT ROUND('{BigEven}'::BIGNUM,-1), ROUND('-{BigEven}'::BIGNUM,-1), "
            + $"TRUNC('{BigEven}'::BIGNUM,-1), TRUNC('-{BigEven}'::BIGNUM,-1), "
            + $"ROUND_EVEN('{BigEven}'::BIGNUM,-1), ROUND_EVEN('-{BigEven}'::BIGNUM,-1), "
            + $"ROUND_BANKERS('{BigOdd}'::BIGNUM,-1), ROUNDBANKERS('-{BigOdd}'::BIGNUM,-1), "
            + $"typeof(ROUND('{BigEven}'::BIGNUM,-1)), typeof(TRUNC('{BigEven}'::BIGNUM,-1)), typeof(ROUND_EVEN('{BigEven}'::BIGNUM,-1))",
            [[even + half, -even - half, even - half, -even + half, even - half, -even + half, odd + half, -odd - half, BigType, BigType, BigType]]);
    }

    /// <summary>Verifies positive and extreme negative precision without scaling overflow.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExtremePrecision()
    {
        var big = BigInteger.Parse(BigEven, CultureInfo.InvariantCulture);
        var unsigned = UInt128.Parse(UnsignedEven, CultureInfo.InvariantCulture);
        await GroupingAssertions.CheckAsync(
            $"SELECT ROUND('{UnsignedEven}'::UHUGEINT,2147483647), TRUNC('{UnsignedEven}'::UHUGEINT,-2147483648), ROUND_EVEN('{UnsignedEven}'::UHUGEINT,-2147483648), "
            + $"ROUND('{BigEven}'::BIGNUM,2147483647), TRUNC('-{BigEven}'::BIGNUM,-2147483648), ROUND_EVEN('{BigEven}'::BIGNUM,-2147483648)",
            [[unsigned, UInt128.Zero, UInt128.Zero, big, BigInteger.Zero, BigInteger.Zero]]);
        await GroupingAssertions.CheckAsync(
            "SELECT ROUND('1'::BIGNUM,-100), TRUNC('-1'::BIGNUM,-100), ROUND_EVEN('1'::BIGNUM,-100)",
            [[BigInteger.Zero, BigInteger.Zero, BigInteger.Zero]]);
    }

    /// <summary>Accepts mapped unsigned and signed wide precision operands and checks their range.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MappedPrecisionOperands()
    {
        const decimal rounded = 1.24M;
        const int places = 2;
        object[] valid = [(uint)places, (ulong)places, (Int128)places];
        var columns = new Dictionary<string, Func<object, object?>> { ["p"] = static row => row };
        foreach (var precision in valid)
        {
            var row = await new[] { precision }.ToAsyncEnumerable().QuerySql("SELECT ROUND(1.235,p) AS r FROM inputs", columns).SingleAsync();
            await Assert.That(row["r"]).IsEqualTo(rounded);
        }

        object[] invalid = [uint.MaxValue, ulong.MaxValue, Int128.MaxValue, Int128.MinValue];
        foreach (var precision in invalid)
        {
            await Assert.That(async () => await new[] { precision }.ToAsyncEnumerable().QuerySql("SELECT ROUND(1.235,p) FROM inputs", columns).SingleAsync()).Throws<OverflowException>();
        }
    }

    /// <summary>Accepts extended-width integer precision operands and rejects out-of-range precision.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExtendedPrecisionOperands()
    {
        var big = BigInteger.Parse(BigEven, CultureInfo.InvariantCulture);
        const int half = 5;
        await GroupingAssertions.CheckAsync(
            $"SELECT ROUND('{BigEven}'::BIGNUM,'0'::UHUGEINT), TRUNC('{BigEven}'::BIGNUM,'-1'::BIGNUM), ROUND_EVEN('{BigEven}'::BIGNUM,'-1'::BIGNUM)",
            [[big, big - half, big - half]]);
        string[] invalid =
        [
            "SELECT ROUND(1,'2147483648'::UHUGEINT)",
            "SELECT TRUNC(1,'2147483648'::BIGNUM)",
            "SELECT ROUND_EVEN(1,'-2147483649'::BIGNUM)",
        ];
        foreach (var sql in invalid)
        {
            await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync()).Throws<OverflowException>();
        }
    }

    /// <summary>Checks that rounding beyond the unsigned 128-bit limit throws.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UnsignedRoundingOverflow()
    {
        await Assert.That(static async () => await new Database().Current.QuerySql($"SELECT ROUND('{UnsignedMax}'::UHUGEINT,-1)", CancellationToken.None).SingleAsync()).Throws<OverflowException>();
        await Assert.That(static async () => await new Database().Current.QuerySql(
            $"SELECT ROUND_EVEN('{UnsignedMax}'::UHUGEINT,-1)",
            CancellationToken.None).SingleAsync()).Throws<OverflowException>();
    }
}
