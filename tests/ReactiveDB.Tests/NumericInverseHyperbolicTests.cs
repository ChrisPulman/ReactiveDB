// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.Tests;

/// <summary>Checks inverse hyperbolic functions for extended SQL integers.</summary>
public sealed class NumericInverseHyperbolicTests
{
    /// <summary>Digits beyond the finite DOUBLE exponent range.</summary>
    private const int HugeZeroCount = 310;

    /// <summary>Inverse-cosine result column.</summary>
    private const string CosineColumn = "cosine";

    /// <summary>Checks conversion to DOUBLE for positive extended integer inputs.</summary>
    /// <param name="type">SQL integer type.</param>
    /// <param name="value">Positive integer text.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("BIGNUM", "2")]
    [Arguments("BIGNUM", "10000000000000000000000000000000000000000")]
    [Arguments("UHUGEINT", "2")]
    [Arguments("UHUGEINT", "340282366920938463463374607431768211455")]
    public async Task PositiveWideInputs_ProduceDoubleResults(string type, string value)
    {
        var sql = $"SELECT asinh(CAST('{value}' AS {type})) AS sine, acosh(CAST('{value}' AS {type})) AS cosine";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        var converted = double.Parse(value, CultureInfo.InvariantCulture);
        await Assert.That(row["sine"]).IsEqualTo(Math.Asinh(converted));
        await Assert.That(row[CosineColumn]).IsEqualTo(Math.Acosh(converted));
    }

    /// <summary>Preserves the sign of a negative BIGNUM through conversion.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NegativeBigInteger_AsinhRetainsSign()
    {
        const string sql = "SELECT asinh(CAST('-10000000000000000000000000000000000000000' AS BIGNUM)) AS value";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["value"]).IsEqualTo(Math.Asinh(-1e40));
    }

    /// <summary>Propagates typed nulls through each inverse operation.</summary>
    /// <param name="type">Extended SQL integer type.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("BIGNUM")]
    [Arguments("UHUGEINT")]
    public async Task TypedNulls_Propagate(string type)
    {
        var sql = $"SELECT asinh(CAST(NULL AS {type})) AS sine, acosh(CAST(NULL AS {type})) AS cosine, atanh(CAST(NULL AS {type})) AS tangent";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["sine"]).IsNull();
        await Assert.That(row[CosineColumn]).IsNull();
        await Assert.That(row["tangent"]).IsNull();
    }

    /// <summary>Checks zero, one and the lower inverse-cosine domain boundary.</summary>
    /// <param name="type">Extended SQL integer type.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("BIGNUM")]
    [Arguments("UHUGEINT")]
    public async Task Boundaries_ProduceExpectedSpecialValues(string type)
    {
        var sql = $"SELECT asinh(CAST(0 AS {type})) AS sine, acosh(CAST(1 AS {type})) AS cosine, "
            + $"acosh(CAST(0 AS {type})) AS outside_cosine, atanh(CAST(0 AS {type})) AS zero_tangent, atanh(CAST(1 AS {type})) AS positive_endpoint";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["sine"]).IsEqualTo(0D);
        await Assert.That(row[CosineColumn]).IsEqualTo(0D);
        await Assert.That(double.IsNaN((double)row["outside_cosine"]!)).IsTrue();
        await Assert.That(row["zero_tangent"]).IsEqualTo(0D);
        await Assert.That(row["positive_endpoint"]).IsEqualTo(double.PositiveInfinity);
    }

    /// <summary>Checks the negative endpoint and negative inverse-cosine input.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NegativeBigInteger_DomainBoundaries()
    {
        const string sql = "SELECT atanh(CAST(-1 AS BIGNUM)) AS endpoint, acosh(CAST(-1 AS BIGNUM)) AS outside_cosine";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["endpoint"]).IsEqualTo(double.NegativeInfinity);
        await Assert.That(double.IsNaN((double)row["outside_cosine"]!)).IsTrue();
    }

    /// <summary>Rejects inverse-tangent inputs outside its closed domain.</summary>
    /// <param name="expression">Extended integer expression.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("CAST(2 AS BIGNUM)")]
    [Arguments("CAST(-2 AS BIGNUM)")]
    [Arguments("CAST(2 AS UHUGEINT)")]
    [Arguments("CAST('340282366920938463463374607431768211455' AS UHUGEINT)")]
    public async Task Atanh_OutsideDomain_Throws(string expression) =>
        await Assert.That(async () => await new Database().Current.QuerySql($"SELECT atanh({expression})", CancellationToken.None).SingleAsync()).Throws<FormatException>();

    /// <summary>Checks DOUBLE overflow during conversion of very large BIGNUM inputs.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task VeryLargeBigInteger_ConvertsToInfinity()
    {
        var digits = $"1{new string('0', HugeZeroCount)}";
        var sql = $"SELECT asinh(CAST('{digits}' AS BIGNUM)) AS positive_sine, "
            + $"asinh(CAST('-{digits}' AS BIGNUM)) AS negative_sine, acosh(CAST('{digits}' AS BIGNUM)) AS cosine";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["positive_sine"]).IsEqualTo(double.PositiveInfinity);
        await Assert.That(row["negative_sine"]).IsEqualTo(double.NegativeInfinity);
        await Assert.That(row[CosineColumn]).IsEqualTo(double.PositiveInfinity);
    }
}
