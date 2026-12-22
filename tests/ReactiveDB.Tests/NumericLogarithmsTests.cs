// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks logarithms on extended integer inputs through SQL.</summary>
public sealed class NumericLogarithmsTests
{
    /// <summary>A representable integer above the signed 64-bit range.</summary>
    private const string LargeInteger = "18446744073709551616";

    /// <summary>The same integer in the double precision input domain.</summary>
    private const double LargeDouble = 18446744073709551616D;

    /// <summary>Maximum absolute error for logarithmic rounding.</summary>
    private const double Tolerance = 1e-12;

    /// <summary>Converts wide inputs to double for unary and two-argument logarithms.</summary>
    /// <param name="type">Extended integer SQL type.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("BIGNUM")]
    [Arguments("UHUGEINT")]
    public async Task WidePositiveValues(string type)
    {
        var number = $"CAST('{LargeInteger}' AS {type})";
        var sql = $"SELECT ln({number}) AS natural, log({number}) AS common, log10({number}) AS ten, "
            + $"log2({number}) AS two, log(CAST('2' AS {type}), {number}) AS based";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(Math.Abs((double)row["natural"]! - Math.Log(LargeDouble))).IsLessThan(Tolerance);
        await Assert.That(Math.Abs((double)row["common"]! - Math.Log10(LargeDouble))).IsLessThan(Tolerance);
        await Assert.That(Math.Abs((double)row["ten"]! - Math.Log10(LargeDouble))).IsLessThan(Tolerance);
        await Assert.That(Math.Abs((double)row["two"]! - Math.Log2(LargeDouble))).IsLessThan(Tolerance);
        await Assert.That(Math.Abs((double)row["based"]! - Math.Log2(LargeDouble))).IsLessThan(Tolerance);
    }

    /// <summary>Rejects zero and negative extended integers and invalid logarithm bases.</summary>
    /// <param name="expression">Invalid SQL expression.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("ln(CAST('0' AS BIGNUM))")]
    [Arguments("log(CAST('-1' AS BIGNUM))")]
    [Arguments("log10(CAST('0' AS BIGNUM))")]
    [Arguments("log2(CAST('-1' AS BIGNUM))")]
    [Arguments("ln(CAST('0' AS UHUGEINT))")]
    [Arguments("log(CAST('0' AS UHUGEINT))")]
    [Arguments("log10(CAST('0' AS UHUGEINT))")]
    [Arguments("log2(CAST('0' AS UHUGEINT))")]
    [Arguments("log(CAST('1' AS BIGNUM), CAST('2' AS BIGNUM))")]
    [Arguments("log(CAST('0' AS UHUGEINT), CAST('2' AS UHUGEINT))")]
    [Arguments("log(CAST('2' AS UHUGEINT), CAST('0' AS UHUGEINT))")]
    public async Task InvalidDomain(string expression)
    {
        var sql = $"SELECT {expression} AS value";
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync()).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Propagates typed nulls for every logarithm and either binary operand.</summary>
    /// <param name="type">Extended integer SQL type.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("BIGNUM")]
    [Arguments("UHUGEINT")]
    public async Task TypedNullsPropagate(string type)
    {
        var missing = $"CAST(NULL AS {type})";
        var two = $"CAST('2' AS {type})";
        var sql = $"SELECT ln({missing}) AS natural, log({missing}) AS common, log10({missing}) AS ten, log2({missing}) AS two, "
            + $"log({missing}, {two}) AS left_null, log({two}, {missing}) AS right_null";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        foreach (var name in new[] { "natural", "common", "ten", "two", "left_null", "right_null" })
        {
            await Assert.That(row[name]).IsNull();
        }
    }
}
