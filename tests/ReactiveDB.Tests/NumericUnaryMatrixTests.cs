// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks MATH-03 and MATH-15 across numeric operand domains.</summary>
public sealed class NumericUnaryMatrixTests
{
    /// <summary>Expected truncate.</summary>
    private const string Truncate = "trunc";

    /// <summary>Expected Column.</summary>
    private const string ExpectedColumn = "expected";

    /// <summary>Value Column.</summary>
    private const string ValueColumn = "value";

    /// <summary>Single Type.</summary>
    private const string SingleType = "FLOAT";

    /// <summary>Expected three.</summary>
    private const decimal Three = 3M;

    /// <summary>Expected two.</summary>
    private const decimal Two = 2M;

    /// <summary>Expected coarse.</summary>
    private const decimal Coarse = 130M;

    /// <summary>Next Even.</summary>
    private const double NextEven = 116D;

    /// <summary>Expected original.</summary>
    private const double Original = 115D;

    /// <summary>Checks exact rounding, aliases, null operands and declarations without source rows.</summary>
    /// <param name="inputType">SQL input declaration.</param>
    /// <param name="roundedType">SQL declaration after rounding.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("TINYINT", "TINYINT")]
    [Arguments("SMALLINT", "SMALLINT")]
    [Arguments("INTEGER", "INTEGER")]
    [Arguments("BIGINT", "BIGINT")]
    [Arguments("HUGEINT", "HUGEINT")]
    [Arguments("UTINYINT", "BIGINT")]
    [Arguments("USMALLINT", "BIGINT")]
    [Arguments("UINTEGER", "BIGINT")]
    [Arguments("UBIGINT", "HUGEINT")]
    [Arguments("UHUGEINT", "UHUGEINT")]
    [Arguments("BIGNUM", "BIGNUM")]
    [Arguments("REAL", "REAL")]
    [Arguments("DOUBLE", "DOUBLE")]
    [Arguments("DECIMAL(18,4)", "DECIMAL(19,4)")]
    public async Task PrecisionByInputType(string inputType, string roundedType)
    {
        string[] functions = ["round", "round_even", "round_bankers", "roundbankers", Truncate];
        foreach (var function in functions)
        {
            var database = new Database();
            var expression = $"{function}(v,-1)";
            var expectedType = function == Truncate ? inputType : roundedType;

            // 115 fits every input domain, including TINYINT; its even midpoint is 120.
            var expectedValue = function == Truncate ? "110" : "120";
            _ = await database.ExecuteSqlAsync($"CREATE TABLE source(v {inputType})", CancellationToken.None);
            await CheckEmptyAndNullAsync(database, expression, expectedType);
            _ = await database.ExecuteSqlAsync("INSERT INTO source VALUES (115)", CancellationToken.None);
            var row = await database.Current.QuerySql(
                $"SELECT {expression} AS actual, CAST({expectedValue} AS {expectedType}) AS expected, typeof({expression}) AS kind, "
                + $"{function}(v,NULL::INTEGER) AS missing FROM source WHERE v IS NOT NULL",
                CancellationToken.None).SingleAsync();
            await Assert.That(row["actual"]).IsEqualTo(row[ExpectedColumn]);
            await Assert.That(row["kind"]).IsEqualTo(expectedType == "REAL" ? SingleType : expectedType);
            await Assert.That(row["missing"]).IsNull();
            await Assert.That(async () => await database.Current.QuerySql(
                $"SELECT {function}(v,2147483648::BIGINT) FROM source WHERE v IS NOT NULL",
                CancellationToken.None).SingleAsync()).Throws<OverflowException>();
        }
    }

    /// <summary>Preserves the unsigned 64-bit magnitude without conversion to binary floating point.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UnsignedBigintAbsoluteBoundary()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE source(v UBIGINT)", CancellationToken.None);
        await CheckEmptyAndNullAsync(database, "abs(v)", "UBIGINT");
        _ = await database.ExecuteSqlAsync("INSERT INTO source VALUES ('18446744073709551615')", CancellationToken.None);
        var row = await database.Current.QuerySql("SELECT abs(v) AS value, typeof(abs(v)) AS kind FROM source WHERE v IS NOT NULL", CancellationToken.None).SingleAsync();
        await Assert.That(row[ValueColumn]).IsEqualTo(ulong.MaxValue);
        await Assert.That(row["kind"]).IsEqualTo("UBIGINT");
    }

    /// <summary>Declares the binary floating-point carrier used by small integer directional rounding.</summary>
    /// <param name="type">SQL input domain.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("TINYINT")]
    [Arguments("SMALLINT")]
    [Arguments("INTEGER")]
    [Arguments("UTINYINT")]
    [Arguments("USMALLINT")]
    [Arguments("UINTEGER")]
    public async Task SmallIntegerDirectionalDeclarations(string type)
    {
        string[] functions = ["ceil", "ceiling", "floor", "even"];
        foreach (var function in functions)
        {
            var database = new Database();
            _ = await database.ExecuteSqlAsync($"CREATE TABLE source(v {type})", CancellationToken.None);
            await CheckEmptyAndNullAsync(database, $"{function}(v)", "DOUBLE");
            _ = await database.ExecuteSqlAsync("INSERT INTO source VALUES (115)", CancellationToken.None);
            var row = await database.Current.QuerySql($"SELECT {function}(v) AS value, typeof({function}(v)) AS kind FROM source WHERE v IS NOT NULL", CancellationToken.None).SingleAsync();
            await Assert.That(row[ValueColumn]).IsEqualTo(function == "even" ? NextEven : Original);
            await Assert.That(row["kind"]).IsEqualTo("DOUBLE");
        }
    }

    /// <summary>Checks the precise acceptance vectors and signed halfway cases in each fractional domain.</summary>
    /// <param name="type">Fractional input type.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("DECIMAL(8,2)")]
    [Arguments("REAL")]
    [Arguments("DOUBLE")]
    public async Task ExactMidpointVectors(string type)
    {
        var row = await new Database().Current.QuerySql(
            $"SELECT round(2.5::{type},0) AS positive, round(-2.5::{type},0) AS negative, round_even(2.5::{type},0) AS even, round(125::{type},-1) AS coarse, "
            + $"round_even(-2.5::{type},0) AS negative_even, trunc(-2.5::{type},0) AS truncated",
            CancellationToken.None).SingleAsync();
        await Assert.That(Convert.ToDecimal(row["positive"], System.Globalization.CultureInfo.InvariantCulture)).IsEqualTo(Three);
        await Assert.That(Convert.ToDecimal(row["negative"], System.Globalization.CultureInfo.InvariantCulture)).IsEqualTo(-Three);
        await Assert.That(Convert.ToDecimal(row["even"], System.Globalization.CultureInfo.InvariantCulture)).IsEqualTo(Two);
        await Assert.That(Convert.ToDecimal(row["coarse"], System.Globalization.CultureInfo.InvariantCulture)).IsEqualTo(Coarse);
        await Assert.That(Convert.ToDecimal(row["negative_even"], System.Globalization.CultureInfo.InvariantCulture)).IsEqualTo(-Two);
        await Assert.That(Convert.ToDecimal(row["truncated"], System.Globalization.CultureInfo.InvariantCulture)).IsEqualTo(-Two);
    }

    /// <summary>Checks every extended unary operation above the exact binary floating-point range.</summary>
    /// <param name="type">Extended input domain.</param>
    /// <param name="value">Exact source integer.</param>
    /// <param name="magnitude">Absolute source integer.</param>
    /// <param name="even">Expected even integer.</param>
    /// <param name="negative">Expected sign predicate.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("BIGINT", "9007199254740993", "9007199254740993", "9007199254740994", false)]
    [Arguments("HUGEINT", "-9007199254740993", "9007199254740993", "-9007199254740994", true)]
    [Arguments("UHUGEINT", "340282366920938463463374607431768211453", "340282366920938463463374607431768211453", "340282366920938463463374607431768211454", false)]
    [Arguments("BIGNUM", "-10000000000000000000000000000000000000125", "10000000000000000000000000000000000000125", "-10000000000000000000000000000000000000126", true)]
    public async Task ExtendedUnaryOperations(string type, string value, string magnitude, string even, bool negative)
    {
        string[] functions = ["abs", "ceil", "ceiling", "floor", "even", "sign", "isfinite", "isinf", "isnan", "signbit"];
        foreach (var function in functions)
        {
            var database = new Database();
            var expectedType = function switch
            {
                "sign" => "TINYINT",
                "isfinite" or "isinf" or "isnan" or "signbit" => "BOOLEAN",
                _ => type,
            };
            _ = await database.ExecuteSqlAsync($"CREATE TABLE source(v {type})", CancellationToken.None);
            await CheckEmptyAndNullAsync(database, $"{function}(v)", expectedType);
            _ = await database.ExecuteSqlAsync($"INSERT INTO source VALUES ('{value}')", CancellationToken.None);
            var expected = function switch
            {
                "abs" => $"'{magnitude}'::{type}",
                "even" => $"'{even}'::{type}",
                "sign" => negative ? "-1::TINYINT" : "1::TINYINT",
                "isfinite" => "true",
                "isinf" or "isnan" => "false",
                "signbit" => negative ? "true" : "false",
                _ => $"'{value}'::{type}",
            };
            var row = await database.Current.QuerySql(
                $"SELECT {function}(v) AS actual, {expected} AS expected, typeof({function}(v)) AS kind FROM source WHERE v IS NOT NULL",
                CancellationToken.None).SingleAsync();
            await Assert.That(row["actual"]).IsEqualTo(row[ExpectedColumn]);
            await Assert.That(row["kind"]).IsEqualTo(expectedType);
        }
    }

    /// <summary>Rejects checked unary overflow and leaves the source value available.</summary>
    /// <param name="type">SQL integer type.</param>
    /// <param name="value">Source boundary.</param>
    /// <param name="expression">Unary operation that exceeds its result range.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("INTEGER", "-2147483648", "abs(v)")]
    [Arguments("BIGINT", "-9223372036854775808", "abs(v)")]
    [Arguments("HUGEINT", "-170141183460469231731687303715884105728", "abs(v)")]
    [Arguments("BIGINT", "9223372036854775807", "even(v)")]
    [Arguments("HUGEINT", "170141183460469231731687303715884105727", "even(v)")]
    [Arguments("UHUGEINT", "340282366920938463463374607431768211455", "even(v)")]
    [Arguments("UHUGEINT", "340282366920938463463374607431768211455", "round(v,-1)")]
    [Arguments("UHUGEINT", "340282366920938463463374607431768211455", "round_even(v,-1)")]
    [Arguments("UHUGEINT", "340282366920938463463374607431768211455", "round_bankers(v,-1)")]
    [Arguments("UHUGEINT", "340282366920938463463374607431768211455", "roundbankers(v,-1)")]
    [Arguments("TINYINT", "127", "round(v,-1)")]
    [Arguments("SMALLINT", "32767", "round_even(v,-1)")]
    [Arguments("INTEGER", "2147483647", "round(v,-1)")]
    [Arguments("BIGINT", "9223372036854775807", "round(v,-1)")]
    public async Task CheckedOverflow(string type, string value, string expression)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync($"CREATE TABLE source(v {type})", CancellationToken.None);
        _ = await database.ExecuteSqlAsync($"INSERT INTO source VALUES ('{value}')", CancellationToken.None);
        await Assert.That(async () => await database.Current.QuerySql($"SELECT {expression} FROM source", CancellationToken.None).SingleAsync()).Throws<OverflowException>();
        var row = await database.Current.QuerySql($"SELECT v, '{value}'::{type} AS expected FROM source", CancellationToken.None).SingleAsync();
        await Assert.That(row["v"]).IsEqualTo(row[ExpectedColumn]);
    }

    /// <summary>Checks declarations independently for empty and all-null relations.</summary>
    /// <param name="database">Database with an empty source table.</param>
    /// <param name="expression">Projected numeric operation.</param>
    /// <param name="expectedType">Required declared result.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckEmptyAndNullAsync(Database database, string expression, string expectedType)
    {
        _ = await database.ExecuteSqlAsync($"CREATE TABLE empty_result AS SELECT {expression} AS value FROM source", CancellationToken.None);
        var schema = await database.Current.QuerySql("DESCRIBE empty_result", CancellationToken.None).SingleAsync();
        await Assert.That(schema["column_type"]).IsEqualTo(expectedType);
        var empty = await database.Current.QuerySql("SELECT value FROM empty_result", CancellationToken.None).ToArrayAsync();
        await Assert.That(empty).IsEmpty();
        _ = await database.ExecuteSqlAsync("INSERT INTO source VALUES (NULL)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync($"CREATE TABLE null_result AS SELECT {expression} AS value FROM source", CancellationToken.None);
        var nullSchema = await database.Current.QuerySql("DESCRIBE null_result", CancellationToken.None).SingleAsync();
        await Assert.That(nullSchema["column_type"]).IsEqualTo(expectedType);
        var row = await database.Current.QuerySql($"SELECT {expression} AS value, typeof({expression}) AS kind FROM source", CancellationToken.None).SingleAsync();
        await Assert.That(row[ValueColumn]).IsNull();
        await Assert.That(row["kind"]).IsEqualTo(expectedType == "REAL" ? SingleType : expectedType);
    }
}
