// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks double-result exponentiation for extended integer operands.</summary>
public sealed class NumericPowerTests
{
    /// <summary>Positive cube result.</summary>
    private const double Eight = 8;

    /// <summary>Negative cube result.</summary>
    private const double NegativeEight = -8;

    /// <summary>Negative exponent result.</summary>
    private const double Quarter = 0.25;

    /// <summary>Squared negative base result.</summary>
    private const double Four = 4;

    /// <summary>Checks aliases for signed, unsigned and mixed extended operands.</summary>
    /// <param name="left">Base SQL expression.</param>
    /// <param name="right">Exponent SQL expression.</param>
    /// <param name="expected">Expected double result.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("2::BIGNUM", "3::BIGNUM", Eight)]
    [Arguments("2::UHUGEINT", "3::UHUGEINT", Eight)]
    [Arguments("(-2)::BIGNUM", "3::UHUGEINT", NegativeEight)]
    [Arguments("(-2)::BIGNUM", "2", Four)]
    [Arguments("2::UHUGEINT", "-2", Quarter)]
    [Arguments("2", "(-2)::BIGNUM", Quarter)]
    [Arguments("2::UHUGEINT", "3::BIGNUM", Eight)]
    [Arguments("2::BIGNUM", "3.0", Eight)]
    public async Task ExtendedIntegersYieldDouble(string left, string right, double expected)
    {
        var sql = $"SELECT ({left}) ^ ({right}) AS caret, pow({left},{right}) AS short_name, power({left},{right}) AS full_name";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        foreach (var value in row.Values)
        {
            await Assert.That(value).IsEqualTo(expected);
            await Assert.That(value!.GetType()).IsEqualTo(typeof(double));
        }
    }

    /// <summary>Null operands propagate through every exponentiation spelling.</summary>
    /// <param name="type">Extended integer declaration.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("BIGNUM")]
    [Arguments("UHUGEINT")]
    public async Task NullOperands(string type)
    {
        var sql = $"SELECT CAST(NULL AS {type}) ^ 2, 2 ^ CAST(NULL AS {type}), "
            + $"pow(CAST(NULL AS {type}),2), pow(2,CAST(NULL AS {type})), power(CAST(NULL AS {type}),2), power(2,CAST(NULL AS {type}))";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        foreach (var value in row.Values)
        {
            await Assert.That(value).IsNull();
        }
    }

    /// <summary>Extended zero bases with negative exponents retain domain rejection.</summary>
    /// <param name="expression">Invalid exponentiation expression.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("0::BIGNUM ^ -1")]
    [Arguments("pow(0::UHUGEINT,-1)")]
    [Arguments("power(0::BIGNUM,(-1)::BIGNUM)")]
    public async Task InvalidDomain(string expression) =>
        await Assert.That(async () => await new Database().Current.QuerySql($"SELECT {expression}", CancellationToken.None).SingleAsync())
            .Throws<ArgumentOutOfRangeException>();
}
