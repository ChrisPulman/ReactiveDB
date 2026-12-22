// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.Tests;

/// <summary>Checks SQL angle conversion across numeric domains.</summary>
public sealed class NumericAnglesTests
{
    /// <summary>Degrees in a half turn.</summary>
    private const double HalfTurn = 180D;

    /// <summary>Converts signed and extended integers to DOUBLE before applying angle factors.</summary>
    /// <param name="expression">SQL numeric expression.</param>
    /// <param name="integer">Exact input as invariant decimal text.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("CAST(-90 AS TINYINT)", "-90")]
    [Arguments("CAST(-180 AS INTEGER)", "-180")]
    [Arguments("CAST('-9223372036854775808' AS BIGINT)", "-9223372036854775808")]
    [Arguments("CAST('-170141183460469231731687303715884105728' AS HUGEINT)", "-170141183460469231731687303715884105728")]
    [Arguments("CAST('340282366920938463463374607431768211455' AS UHUGEINT)", "340282366920938463463374607431768211455")]
    [Arguments("CAST('10000000000000000000000000000000000000000' AS BIGNUM)", "10000000000000000000000000000000000000000")]
    [Arguments("CAST('-10000000000000000000000000000000000000000' AS BIGNUM)", "-10000000000000000000000000000000000000000")]
    public async Task ExtendedIntegerInputs_ReturnDouble(string expression, string integer)
    {
        var input = double.Parse(integer, CultureInfo.InvariantCulture);
        var row = await new Database().Current.QuerySql(
            $"SELECT degrees({expression}) AS d, radians({expression}) AS r",
            CancellationToken.None).SingleAsync();
        var degrees = await Assert.That(row["d"]).IsTypeOf<double>();
        var radians = await Assert.That(row["r"]).IsTypeOf<double>();
        await Assert.That(degrees).IsEqualTo(input * (HalfTurn / Math.PI));
        await Assert.That(radians).IsEqualTo(input * (Math.PI / HalfTurn));
    }

    /// <summary>Converts signed fractional inputs without losing their sign or result type.</summary>
    /// <param name="expression">SQL fractional numeric expression.</param>
    /// <param name="input">Equivalent DOUBLE input.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("CAST('-7.5' AS DECIMAL(10,1))", -7.5D)]
    [Arguments("CAST(2.5 AS FLOAT)", 2.5D)]
    [Arguments("CAST(-0.5 AS DOUBLE)", -0.5D)]
    public async Task FractionalInputs_ReturnDouble(string expression, double input)
    {
        var row = await new Database().Current.QuerySql(
            $"SELECT degrees({expression}) AS d, radians({expression}) AS r",
            CancellationToken.None).SingleAsync();
        var degrees = await Assert.That(row["d"]).IsTypeOf<double>();
        var radians = await Assert.That(row["r"]).IsTypeOf<double>();
        await Assert.That(degrees).IsEqualTo(input * (HalfTurn / Math.PI));
        await Assert.That(radians).IsEqualTo(input * (Math.PI / HalfTurn));
    }

    /// <summary>Propagates typed and untyped null inputs.</summary>
    /// <param name="expression">SQL null expression.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("NULL")]
    [Arguments("CAST(NULL AS BIGNUM)")]
    [Arguments("CAST(NULL AS UHUGEINT)")]
    [Arguments("CAST(NULL AS BIGINT)")]
    public async Task NullInput_ReturnsNull(string expression)
    {
        var row = await new Database().Current.QuerySql(
            $"SELECT degrees({expression}) AS d, radians({expression}) AS r",
            CancellationToken.None).SingleAsync();
        await Assert.That(row["d"]).IsNull();
        await Assert.That(row["r"]).IsNull();
    }

    /// <summary>Rejects nonnumeric values and incorrect function arity.</summary>
    /// <param name="expression">Invalid function call.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("degrees('x')")]
    [Arguments("radians(TRUE)")]
    [Arguments("degrees()")]
    [Arguments("radians(1, 2)")]
    public async Task InvalidInput_ThrowsFormatException(string expression) =>
        await Assert.That(async () => await new Database().Current.QuerySql($"SELECT {expression}", CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
}
