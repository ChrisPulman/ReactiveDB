// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB.Tests;

/// <summary>Checks declared types for numeric unary functions and trigonometry.</summary>
public sealed class NumericUnaryDeclarationTests
{
    /// <summary>Expected even result from the odd sample value.</summary>
    private const int EvenValue = 124;

    /// <summary>Expected sample value for identity on positive integers.</summary>
    private const int SampleValue = 123;

    /// <summary>Projected result column.</summary>
    private const string ValueColumn = "value";

    /// <summary>Double precision SQL declaration.</summary>
    private const string DoubleType = "DOUBLE";

    /// <summary>Preserves extended integer declarations for null, empty and non-null results.</summary>
    /// <param name="function">Unary function.</param>
    /// <param name="type">Extended integer type.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("abs", "UHUGEINT")]
    [Arguments("ceil", "UHUGEINT")]
    [Arguments("ceiling", "UHUGEINT")]
    [Arguments("floor", "UHUGEINT")]
    [Arguments("even", "UHUGEINT")]
    [Arguments("abs", "BIGNUM")]
    [Arguments("ceil", "BIGNUM")]
    [Arguments("ceiling", "BIGNUM")]
    [Arguments("floor", "BIGNUM")]
    [Arguments("even", "BIGNUM")]
    public async Task ExtendedIntegerTypes(string function, string type)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync($"CREATE TABLE source (v {type})", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("INSERT INTO source VALUES (123), (NULL)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync($"CREATE TABLE output AS SELECT {function}(v) AS value FROM source WHERE false", CancellationToken.None);
        await Assert.That(await TypeAsync(database)).IsEqualTo(type);
        var nullRow = await database.Current.QuerySql($"SELECT {function}(v) AS value, typeof({function}(v)) AS kind FROM source WHERE v IS NULL", CancellationToken.None).SingleAsync();
        await Assert.That(nullRow[ValueColumn]).IsNull();
        await Assert.That(nullRow["kind"]).IsEqualTo(type);
        var row = await database.Current.QuerySql($"SELECT {function}(v) AS value FROM source WHERE v IS NOT NULL", CancellationToken.None).SingleAsync();
        var expected = function == "even" ? EvenValue : SampleValue;
        var result = type == "UHUGEINT" ? (object)(UInt128)expected : new BigInteger(expected);
        await Assert.That(row[ValueColumn]).IsEqualTo(result);
    }

    /// <summary>Declares DOUBLE for trigonometric functions even when no input row is available.</summary>
    /// <param name="expression">SQL trigonometric expression.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("sin(v)")]
    [Arguments("cos(v)")]
    [Arguments("tan(v)")]
    [Arguments("cot(v)")]
    [Arguments("asin(v)")]
    [Arguments("acos(v)")]
    [Arguments("atan(v)")]
    [Arguments("sinh(v)")]
    [Arguments("cosh(v)")]
    [Arguments("tanh(v)")]
    [Arguments("asinh(v)")]
    [Arguments("acosh(v)")]
    [Arguments("atanh(v)")]
    [Arguments("degrees(v)")]
    [Arguments("radians(v)")]
    [Arguments("atan2(v, v)")]
    public async Task TrigonometricTypes(string expression)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE source (v DOUBLE)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("INSERT INTO source VALUES (1.0), (NULL)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync($"CREATE TABLE output AS SELECT {expression} AS value FROM source WHERE false", CancellationToken.None);
        await Assert.That(await TypeAsync(database)).IsEqualTo(DoubleType);
        var nullRow = await database.Current.QuerySql($"SELECT {expression} AS value, typeof({expression}) AS kind FROM source WHERE v IS NULL", CancellationToken.None).SingleAsync();
        await Assert.That(nullRow[ValueColumn]).IsNull();
        await Assert.That(nullRow["kind"]).IsEqualTo(DoubleType);
        var row = await database.Current.QuerySql($"SELECT {expression} AS value FROM source WHERE v IS NOT NULL", CancellationToken.None).SingleAsync();
        await Assert.That(row[ValueColumn] is double).IsTrue();
    }

    /// <summary>Preserves runtime inference for ordinary numeric operands and existing fixed text metadata.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExistingUnaryBehavior()
    {
        const string sql = "SELECT typeof(abs(1::INTEGER)) AS a, typeof(ceil(1::INTEGER)) AS b, typeof(upper(NULL::VARCHAR)) AS c";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["a"]).IsEqualTo("INTEGER");
        await Assert.That(row["b"]).IsEqualTo(DoubleType);
        await Assert.That(row["c"]).IsEqualTo("VARCHAR");
    }

    /// <summary>Checks the result domain without requiring a populated source row.</summary>
    /// <param name="expression">Rounding expression.</param>
    /// <param name="expected">Expected SQL type.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("ceil(v::BIGINT)", "BIGINT")]
    [Arguments("ceiling(v::UBIGINT)", "UBIGINT")]
    [Arguments("floor(v::HUGEINT)", "HUGEINT")]
    [Arguments("even(v::BIGINT)", "BIGINT")]
    [Arguments("round(v::INTEGER)", "INTEGER")]
    [Arguments("round_even(v::UTINYINT, -1)", "BIGINT")]
    [Arguments("round_bankers(v::USMALLINT, 0)", "BIGINT")]
    [Arguments("roundbankers(v::UINTEGER, 2)", "BIGINT")]
    [Arguments("round(v::UBIGINT)", "HUGEINT")]
    [Arguments("trunc(v::UBIGINT)", "UBIGINT")]
    [Arguments("trunc(v::UINTEGER, -1)", "UINTEGER")]
    [Arguments("trunc(v::UHUGEINT)", "UHUGEINT")]
    [Arguments("round(v::BIGNUM)", "BIGNUM")]
    public async Task RoundingTypes(string expression, string expected)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE source (v INTEGER)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync($"CREATE TABLE output AS SELECT {expression} AS value FROM source", CancellationToken.None);
        await Assert.That(await TypeAsync(database)).IsEqualTo(expected);
        _ = await database.ExecuteSqlAsync("INSERT INTO source VALUES (NULL)", CancellationToken.None);
        var row = await database.Current.QuerySql($"SELECT {expression} AS value, typeof({expression}) AS kind FROM source", CancellationToken.None).SingleAsync();
        await Assert.That(row[ValueColumn]).IsNull();
        await Assert.That(row["kind"]).IsEqualTo(expected);
    }

    /// <summary>Reads the inferred type from the empty output table.</summary>
    /// <param name="database">Database containing the output table.</param>
    /// <returns>Persisted type declaration.</returns>
    private static async Task<object?> TypeAsync(Database database)
    {
        var row = await database.Current.QuerySql("SELECT type FROM pragma_table_info('output') WHERE cid = 0", CancellationToken.None).SingleAsync();
        return row["type"];
    }
}
