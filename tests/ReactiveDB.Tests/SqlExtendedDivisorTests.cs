// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Numerics;

namespace ReactiveDB.Tests;

/// <summary>Checks divisor functions with extended integer operands.</summary>
public sealed class SqlExtendedDivisorTests
{
    /// <summary>A value beyond the unsigned 128-bit range.</summary>
    private const string Huge = "10000000000000000000000000000000000000000";

    /// <summary>Three times the large value.</summary>
    private const string TripleHuge = "30000000000000000000000000000000000000000";

    /// <summary>The largest unsigned 128-bit value.</summary>
    private const string Maximum = "340282366920938463463374607431768211455";

    /// <summary>Checks both names, signed inputs, zero, and arbitrary precision results.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public Task BigNumberFunctions()
    {
        const int ten = 10;
        var huge = BigInteger.Parse(Huge, CultureInfo.InvariantCulture);
        var triple = BigInteger.Parse(TripleHuge, CultureInfo.InvariantCulture);
        return GroupingAssertions.CheckAsync(
            $"SELECT gcd('-{Huge}'::BIGNUM,30), greatest_common_divisor(30,'-{Huge}'::BIGNUM), "
            + $"lcm('-{Huge}'::BIGNUM,30), least_common_multiple(30,'-{Huge}'::BIGNUM), "
            + $"gcd('0'::BIGNUM,'0'::BIGNUM), gcd('0'::BIGNUM,'-{Huge}'::BIGNUM), "
            + $"lcm('0'::BIGNUM,'0'::BIGNUM), lcm('0'::BIGNUM,'{Huge}'::BIGNUM)",
            [[new BigInteger(ten), new BigInteger(ten), triple, triple, BigInteger.Zero, huge, BigInteger.Zero, BigInteger.Zero]]);
    }

    /// <summary>Checks unsigned pairs retain their type and mixed operands yield arbitrary precision.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public Task UnsignedAndMixedFunctions()
    {
        const int three = 3;
        const int six = 6;
        const int thirtySix = 36;
        return GroupingAssertions.CheckAsync(
            $"SELECT gcd('{Maximum}'::UHUGEINT, '3'::UHUGEINT), greatest_common_divisor('0'::UHUGEINT, '{Maximum}'::UHUGEINT), "
            + $"lcm('{Maximum}'::UHUGEINT, '1'::UHUGEINT), least_common_multiple('0'::UHUGEINT, '0'::UHUGEINT), "
            + $"gcd('{Maximum}'::UHUGEINT, -3), greatest_common_divisor(-3, '{Maximum}'::UHUGEINT), "
            + $"lcm('{Maximum}'::UHUGEINT, 1), least_common_multiple(1, '{Maximum}'::UHUGEINT), "
            + "gcd('12'::UHUGEINT, '18'::BIGNUM), lcm('12'::BIGNUM, '18'::UHUGEINT)",
            [[(UInt128)three, UInt128.MaxValue, UInt128.MaxValue, UInt128.Zero,
                new BigInteger(three), new BigInteger(three), BigInteger.Parse(Maximum, CultureInfo.InvariantCulture),
            BigInteger.Parse(Maximum, CultureInfo.InvariantCulture), new BigInteger(six), new BigInteger(thirtySix)]]);
    }

    /// <summary>Rejects fractional inputs on either side of extended operands.</summary>
    /// <param name="sql">Expression to evaluate.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT gcd('12'::BIGNUM, 1.5)")]
    [Arguments("SELECT greatest_common_divisor(1.5, '12'::UHUGEINT)")]
    [Arguments("SELECT lcm('12'::UHUGEINT, 1.5)")]
    [Arguments("SELECT least_common_multiple(1.5, '12'::BIGNUM)")]
    public async Task FractionalOperands(string sql) =>
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync()).Throws<FormatException>();

    /// <summary>Checks that unsigned pair least common multiples reject overflow.</summary>
    /// <param name="function">Function name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("lcm")]
    [Arguments("least_common_multiple")]
    public async Task UnsignedOverflow(string function) =>
        await Assert.That(async () => await new Database().Current.QuerySql(
            $"SELECT {function}('{Maximum}'::UHUGEINT, '2'::UHUGEINT)",
            CancellationToken.None).SingleAsync()).Throws<OverflowException>();
}
