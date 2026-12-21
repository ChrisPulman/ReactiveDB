// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Numerics;

namespace ReactiveDB.Tests;

/// <summary>Verifies factorial for extended integer operands in SQL.</summary>
public sealed class SqlExtendedFactorialTests
{
    /// <summary>The result column name.</summary>
    private const string Result = "result";

    /// <summary>Returns exact arbitrary precision values for both factorial syntaxes and operand types.</summary>
    /// <param name="expression">The SQL factorial expression.</param>
    /// <param name="expected">The exact decimal value.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("factorial('0'::BIGNUM)", "1")]
    [Arguments("('1'::BIGNUM)!", "1")]
    [Arguments("factorial('5'::UHUGEINT)", "120")]
    [Arguments("('5'::UHUGEINT)!", "120")]
    [Arguments("factorial('50'::BIGNUM)", "30414093201713378043612608166064768844377641568960512000000000000")]
    [Arguments("('50'::BIGNUM)!", "30414093201713378043612608166064768844377641568960512000000000000")]
    [Arguments("factorial('50'::UHUGEINT)", "30414093201713378043612608166064768844377641568960512000000000000")]
    [Arguments("('50'::UHUGEINT)!", "30414093201713378043612608166064768844377641568960512000000000000")]
    public async Task ExtendedOperandsReturnExactBigInteger(string expression, string expected)
    {
        var row = await new Database().Current.QuerySql($"SELECT {expression} AS result", CancellationToken.None).SingleAsync();
        await Assert.That(row[Result]).IsTypeOf<BigInteger>();
        await Assert.That((BigInteger)row[Result]!).IsEqualTo(BigInteger.Parse(expected, CultureInfo.InvariantCulture));
    }

    /// <summary>Accepts the largest supported factorial without converting its result to text.</summary>
    /// <param name="expression">The SQL factorial expression at the limit.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("factorial('25205'::BIGNUM)")]
    [Arguments("('25205'::BIGNUM)!")]
    [Arguments("factorial('25205'::UHUGEINT)")]
    [Arguments("('25205'::UHUGEINT)!")]
    public async Task MaximumInputIsAccepted(string expression)
    {
        const long expectedBitLength = 332_179;
        var row = await new Database().Current.QuerySql($"SELECT {expression} AS result", CancellationToken.None).SingleAsync();
        await Assert.That(row[Result]).IsTypeOf<BigInteger>();
        await Assert.That(((BigInteger)row[Result]!).GetBitLength()).IsEqualTo(expectedBitLength);
    }

    /// <summary>Rejects negative and oversized extended integer operands.</summary>
    /// <param name="expression">The SQL factorial expression outside the supported range.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("factorial('-1'::BIGNUM)")]
    [Arguments("('-1'::BIGNUM)!")]
    [Arguments("factorial('25206'::BIGNUM)")]
    [Arguments("('25206'::BIGNUM)!")]
    [Arguments("factorial('25206'::UHUGEINT)")]
    [Arguments("('25206'::UHUGEINT)!")]
    [Arguments("factorial('340282366920938463463374607431768211455'::UHUGEINT)")]
    [Arguments("('340282366920938463463374607431768211455'::UHUGEINT)!")]
    [Arguments("factorial('340282366920938463463374607431768211456'::BIGNUM)")]
    [Arguments("('340282366920938463463374607431768211456'::BIGNUM)!")]
    public async Task OutOfRangeOperandsThrow(string expression) =>
        await Assert.That(async () => await new Database().Current.QuerySql($"SELECT {expression} AS result", CancellationToken.None).SingleAsync()).Throws<OverflowException>();
}
