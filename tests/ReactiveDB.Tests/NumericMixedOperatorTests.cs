// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Numerics;

namespace ReactiveDB.Tests;

/// <summary>Checks exact extended-integer quotient and remainder operators and aliases.</summary>
public sealed class NumericMixedOperatorTests
{
    /// <summary>Quotient output column.</summary>
    private const string Quotient = "quotient";

    /// <summary>Remainder output column.</summary>
    private const string Remainder = "remainder";

    /// <summary>Mixed extended operands retain precision and truncate signed division toward zero.</summary>
    /// <param name="left">Left SQL operand.</param>
    /// <param name="right">Right SQL operand.</param>
    /// <param name="quotient">Expected exact quotient.</param>
    /// <param name="remainder">Expected exact signed remainder.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("7::UHUGEINT", "2::INTEGER", "3", "1")]
    [Arguments("-7::INTEGER", "2::UHUGEINT", "-3", "-1")]
    [Arguments("7::UHUGEINT", "-2::BIGINT", "-3", "1")]
    [Arguments("-7::BIGNUM", "2::UHUGEINT", "-3", "-1")]
    [Arguments("-7::BIGNUM", "2::BIGINT", "-3", "-1")]
    [Arguments("7::INTEGER", "-2::BIGNUM", "-3", "1")]
    [Arguments("'340282366920938463463374607431768211455'::UHUGEINT", "2::BIGNUM", "170141183460469231731687303715884105727", "1")]
    [Arguments("'10000000000000000000000000000000000000001'::BIGNUM", "2::UHUGEINT", "5000000000000000000000000000000000000000", "1")]
    public async Task MixedExactDivisionAndRemainder(string left, string right, string quotient, string remainder)
    {
        var snapshot = new Database().Current;
        foreach (var named in new[] { false, true })
        {
            var division = named ? $"divide({left}, {right})" : $"({left}) // ({right})";
            var modulo = named ? $"mod({left}, {right})" : $"({left}) % ({right})";
            var row = await snapshot.QuerySql($"SELECT {division} AS quotient, {modulo} AS remainder", CancellationToken.None).SingleAsync();
            await Assert.That(row[Quotient]).IsEqualTo(BigInteger.Parse(quotient, CultureInfo.InvariantCulture));
            await Assert.That(row[Remainder]).IsEqualTo(BigInteger.Parse(remainder, CultureInfo.InvariantCulture));
        }
    }

    /// <summary>Null operands and zero divisors propagate null through operators and named aliases.</summary>
    /// <param name="left">Left SQL operand.</param>
    /// <param name="right">Right SQL operand.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("7::UHUGEINT", "0::BIGNUM")]
    [Arguments("7::BIGNUM", "0::UHUGEINT")]
    [Arguments("NULL::UHUGEINT", "2::BIGNUM")]
    [Arguments("7::BIGNUM", "NULL::UHUGEINT")]
    public async Task MixedNullAndZeroDivisors(string left, string right)
    {
        var row = await new Database().Current.QuerySql(
            $"SELECT ({left}) // ({right}) AS quotient, ({left}) % ({right}) AS remainder, divide({left}, {right}) AS named_q, mod({left}, {right}) AS named_r",
            CancellationToken.None).SingleAsync();
        foreach (var value in row.Values)
        {
            await Assert.That(value).IsNull();
        }
    }
}
