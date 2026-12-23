// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks IEEE floating-point unary negation through SQL.</summary>
public sealed class IeeeNegationTests
{
    /// <summary>SQL type name for single precision.</summary>
    private const string Float = "FLOAT";

    /// <summary>SQL type name for double precision.</summary>
    private const string Double = "DOUBLE";

    /// <summary>Result value alias.</summary>
    private const string Value = "value";

    /// <summary>Type name alias.</summary>
    private const string Kind = "kind";

    /// <summary>Sign bit alias.</summary>
    private const string Sign = "sign";

    /// <summary>Negation flips signed zero without changing its floating-point type.</summary>
    /// <param name="expression">SQL expression returning zero.</param>
    /// <param name="type">Expected SQL type.</param>
    /// <param name="negative">Expected zero sign.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("-CAST(0 AS DOUBLE)", Double, true)]
    [Arguments("-CAST('-0' AS DOUBLE)", Double, false)]
    [Arguments("-(-CAST(0 AS DOUBLE))", Double, false)]
    [Arguments("-(-(-CAST(0 AS DOUBLE)))", Double, true)]
    [Arguments("-CAST(0 AS FLOAT)", Float, true)]
    [Arguments("-CAST('-0' AS FLOAT)", Float, false)]
    [Arguments("-(-CAST(0 AS FLOAT))", Float, false)]
    [Arguments("-(-(-CAST(0 AS FLOAT)))", Float, true)]
    [Arguments("-0e0", Double, true)]
    [Arguments("-(-0e0)", Double, false)]
    [Arguments("-(-(-0e0))", Double, true)]
    public async Task SignedZero(string expression, string type, bool negative)
    {
        var row = await new Database().Current.QuerySql(
            $"SELECT {expression} AS value, TYPEOF({expression}) AS kind, SIGNBIT({expression}) AS sign",
            CancellationToken.None).SingleAsync();
        await Assert.That(row[Kind]).IsEqualTo(type);
        await Assert.That(row[Sign]).IsEqualTo(negative);
        if (type == Float)
        {
            await Assert.That(row[Value] is float).IsTrue();
            await Assert.That(BitConverter.SingleToInt32Bits((float)row[Value]!)).IsEqualTo(negative ? int.MinValue : 0);
        }
        else
        {
            await Assert.That(row[Value] is double).IsTrue();
            await Assert.That(BitConverter.DoubleToInt64Bits((double)row[Value]!)).IsEqualTo(negative ? long.MinValue : 0L);
        }
    }

    /// <summary>Negates finite typed operands while preserving their CLR and SQL types.</summary>
    /// <param name="expression">SQL floating expression.</param>
    /// <param name="type">Expected SQL type.</param>
    /// <param name="expected">Expected numeric result.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("-CAST(1.5 AS DOUBLE)", Double, -1.5)]
    [Arguments("-(-CAST(1.5 AS DOUBLE))", Double, 1.5)]
    [Arguments("-CAST(1.5 AS FLOAT)", Float, -1.5)]
    [Arguments("-(-CAST(1.5 AS FLOAT))", Float, 1.5)]
    public async Task FiniteValues(string expression, string type, double expected)
    {
        var row = await new Database().Current.QuerySql(
            $"SELECT {expression} AS value, TYPEOF({expression}) AS kind, SIGNBIT({expression}) AS sign",
            CancellationToken.None).SingleAsync();
        await Assert.That(row[Kind]).IsEqualTo(type);
        await Assert.That(row[Sign]).IsEqualTo(expected < 0);
        if (type == Float)
        {
            await Assert.That(row[Value] is float).IsTrue();
            await Assert.That(BitConverter.SingleToInt32Bits((float)row[Value]!)).IsEqualTo(BitConverter.SingleToInt32Bits((float)expected));
        }
        else
        {
            await Assert.That(row[Value] is double).IsTrue();
            await Assert.That(BitConverter.DoubleToInt64Bits((double)row[Value]!)).IsEqualTo(BitConverter.DoubleToInt64Bits(expected));
        }
    }

    /// <summary>Typed null operands and SIGNBIT remain null after negation.</summary>
    /// <param name="type">Floating-point SQL type.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(Double)]
    [Arguments(Float)]
    public async Task TypedNull(string type)
    {
        var row = await new Database().Current.QuerySql(
            $"SELECT -CAST(NULL AS {type}) AS value, TYPEOF(-CAST(NULL AS {type})) AS kind, SIGNBIT(-CAST(NULL AS {type})) AS sign",
            CancellationToken.None).SingleAsync();
        await Assert.That(row[Value]).IsNull();
        await Assert.That(row[Kind]).IsEqualTo(type);
        await Assert.That(row[Sign]).IsNull();
    }
}
