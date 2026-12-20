// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Numerics;

namespace ReactiveDB.Tests;

/// <summary>Verifies binomial coefficients with extended integer operands.</summary>
public sealed class SqlExtendedBinomialTests
{
    /// <summary>The result column name.</summary>
    private const string Result = "result";

    /// <summary>Checks exact coefficients and the result type for mixed extended operands.</summary>
    /// <param name="expression">Binomial expression.</param>
    /// <param name="expected">Expected integer in invariant notation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("binom('200'::BIGNUM, 100)", "90548514656103281165404177077484163874504589675413336841320")]
    [Arguments("binom(200, '100'::BIGNUM)", "90548514656103281165404177077484163874504589675413336841320")]
    [Arguments("binom(200::UHUGEINT, 3)", "1313400")]
    [Arguments("binom(200, 3::UHUGEINT)", "1313400")]
    [Arguments("binom('200'::BIGNUM, 197::UHUGEINT)", "1313400")]
    [Arguments("binom(200::UHUGEINT, '3'::BIGNUM)", "1313400")]
    [Arguments("binom('340282366920938463463374607431768211456'::BIGNUM, 1)", "340282366920938463463374607431768211456")]
    [Arguments("binom('5'::BIGNUM, 6)", "0")]
    [Arguments("binom(5, 6::UHUGEINT)", "0")]
    [Arguments("binom('5'::BIGNUM, 0)", "1")]
    [Arguments("binom(5::UHUGEINT, 5)", "1")]
    public async Task ExactResults(string expression, string expected)
    {
        var row = await new Database().Current.QuerySql($"SELECT {expression} AS result", CancellationToken.None).SingleAsync();
        await Assert.That(row[Result]).IsTypeOf<BigInteger>();
        await Assert.That(row[Result]).IsEqualTo(BigInteger.Parse(expected, CultureInfo.InvariantCulture));
    }

    /// <summary>Rejects negative extended and mixed operands.</summary>
    /// <param name="expression">Binomial expression.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("binom('-1'::BIGNUM, 0)")]
    [Arguments("binom(0, '-1'::BIGNUM)")]
    [Arguments("binom(-1, 0::UHUGEINT)")]
    [Arguments("binom(0::UHUGEINT, -1)")]
    public async Task NegativeOperands(string expression) =>
        await Assert.That(async () => await new Database().Current.QuerySql($"SELECT {expression}", CancellationToken.None).SingleAsync()).Throws<OverflowException>();

    /// <summary>Rejects nonintegral operands even when the other operand is extended.</summary>
    /// <param name="expression">Binomial expression.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("binom(1.5, '1'::BIGNUM)")]
    [Arguments("binom('2'::BIGNUM, 1.5)")]
    [Arguments("binom(1.5, 1::UHUGEINT)")]
    [Arguments("binom(2::UHUGEINT, 1.5)")]
    public async Task FractionalOperands(string expression) =>
        await Assert.That(async () => await new Database().Current.QuerySql($"SELECT {expression}", CancellationToken.None).SingleAsync()).Throws<FormatException>();

    /// <summary>Rejects a coefficient exceeding the supported magnitude.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task OversizedCoefficient() =>
        await Assert.That(static async () => await new Database().Current.QuerySql(
            "SELECT binom('2000000'::BIGNUM, 1000000::UHUGEINT)",
            CancellationToken.None).SingleAsync()).Throws<OverflowException>();
}
