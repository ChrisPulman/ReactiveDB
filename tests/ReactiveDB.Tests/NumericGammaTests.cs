// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.Tests;

/// <summary>Checks gamma functions with extended integer inputs.</summary>
public sealed class NumericGammaTests
{
    /// <summary>Gamma result column.</summary>
    private const string ValueColumn = "value";

    /// <summary>Logarithmic gamma result column.</summary>
    private const string LogColumn = "log_value";

    /// <summary>Absolute tolerance for small logarithmic gamma values.</summary>
    private const double SmallTolerance = 1e-12;

    /// <summary>Relative tolerance for the large-input logarithmic approximation.</summary>
    private const double LargeTolerance = 1e-12;

    /// <summary>Checks ordinary finite values and typed null propagation for both extended carriers.</summary>
    /// <param name="type">SQL extended integer type.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("BIGNUM")]
    [Arguments("UHUGEINT")]
    public async Task ExtendedInputs_ReturnDoubleAndPropagateNull(string type)
    {
        const double factorial = 24;
        var sql = $"SELECT gamma(CAST(5 AS {type})) AS value, lgamma(CAST(5 AS {type})) AS log_value, "
            + $"gamma(CAST(NULL AS {type})) AS null_value, lgamma(CAST(NULL AS {type})) AS null_log";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        var value = await Assert.That(row[ValueColumn]).IsTypeOf<double>();
        var logValue = await Assert.That(row[LogColumn]).IsTypeOf<double>();
        await Assert.That(value).IsEqualTo(factorial);
        await Assert.That(Math.Abs(logValue - Math.Log(factorial))).IsLessThan(SmallTolerance);
        await Assert.That(row["null_value"]).IsNull();
        await Assert.That(row["null_log"]).IsNull();
    }

    /// <summary>Uses the established infinite zero pole for either extended integer type.</summary>
    /// <param name="type">SQL extended integer type.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("BIGNUM")]
    [Arguments("UHUGEINT")]
    public async Task ZeroPole_ReturnsPositiveInfinity(string type)
    {
        var row = await new Database().Current.QuerySql(
            $"SELECT gamma(CAST(0 AS {type})) AS value, lgamma(CAST(0 AS {type})) AS log_value",
            CancellationToken.None).SingleAsync();
        var value = await Assert.That(row[ValueColumn]).IsTypeOf<double>();
        var logValue = await Assert.That(row[LogColumn]).IsTypeOf<double>();
        await Assert.That(double.IsPositiveInfinity(value)).IsTrue();
        await Assert.That(double.IsPositiveInfinity(logValue)).IsTrue();
    }

    /// <summary>Uses NaN for gamma and positive infinity for logarithmic gamma at negative integer poles.</summary>
    /// <param name="number">Negative BIGNUM input.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("-1")]
    [Arguments("-2")]
    [Arguments("-9007199254740993")]
    public async Task NegativeBigNumberPole_ReturnsNaNAndInfinity(string number)
    {
        var row = await new Database().Current.QuerySql(
            $"SELECT gamma(CAST('{number}' AS BIGNUM)) AS value, lgamma(CAST('{number}' AS BIGNUM)) AS log_value",
            CancellationToken.None).SingleAsync();
        var value = await Assert.That(row[ValueColumn]).IsTypeOf<double>();
        var logValue = await Assert.That(row[LogColumn]).IsTypeOf<double>();
        await Assert.That(double.IsNaN(value)).IsTrue();
        await Assert.That(double.IsPositiveInfinity(logValue)).IsTrue();
    }

    /// <summary>Handles positive integers above double's exact integer range and preserves finite logarithmic magnitude.</summary>
    /// <param name="type">SQL extended integer type.</param>
    /// <param name="number">Positive input larger than the exact binary64 integer range.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("UHUGEINT", "340282366920938463463374607431768211455")]
    [Arguments("BIGNUM", "10000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000")]
    public async Task LargePositiveInput_OverflowsGammaButKeepsFiniteLog(string type, string number)
    {
        var row = await new Database().Current.QuerySql(
            $"SELECT gamma(CAST('{number}' AS {type})) AS value, lgamma(CAST('{number}' AS {type})) AS log_value",
            CancellationToken.None).SingleAsync();
        var value = await Assert.That(row[ValueColumn]).IsTypeOf<double>();
        var logValue = await Assert.That(row[LogColumn]).IsTypeOf<double>();
        var input = double.Parse(number, CultureInfo.InvariantCulture);
        var approximation = input * (Math.Log(input) - 1);
        await Assert.That(double.IsPositiveInfinity(value)).IsTrue();
        await Assert.That(double.IsFinite(logValue)).IsTrue();
        await Assert.That(Math.Abs((logValue - approximation) / approximation)).IsLessThan(LargeTolerance);
    }
}
