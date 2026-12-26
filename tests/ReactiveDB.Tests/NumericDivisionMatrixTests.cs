// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks quotient, power and logarithm overloads for MATH-01, MATH-02 and MATH-05.</summary>
public sealed class NumericDivisionMatrixTests
{
    /// <summary>Single precision input.</summary>
    private const string RealType = "REAL";

    /// <summary>Double precision result.</summary>
    private const string DoubleType = "DOUBLE";

    /// <summary>Checks numeric result declarations without requiring a non-null sample.</summary>
    /// <param name="type">Operand type.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("TINYINT")]
    [Arguments("UTINYINT")]
    [Arguments("SMALLINT")]
    [Arguments("USMALLINT")]
    [Arguments("INTEGER")]
    [Arguments("UINTEGER")]
    [Arguments("BIGINT")]
    [Arguments("UBIGINT")]
    [Arguments("HUGEINT")]
    [Arguments("UHUGEINT")]
    [Arguments("BIGNUM")]
    [Arguments(RealType)]
    [Arguments(DoubleType)]
    [Arguments("DECIMAL(18,4)")]
    [Arguments("DECIMAL(38,18)")]
    public async Task NumericInputs(string type)
    {
        var database = new Database();
        var token = CancellationToken.None;
        _ = await database.ExecuteSqlAsync($"CREATE TABLE operands (n {type})", token);
        var quotient = type.StartsWith("DECIMAL", StringComparison.Ordinal) ? DoubleType : type;
        var floating = type == RealType ? type : DoubleType;
        var divisor = $"2::{type}";
        (string Expression, string Declaration, string Value)[] cases =
        [
            ($"n / {divisor}", DoubleType, "4.5"),
            ($"n // {divisor}", quotient, quotient is DoubleType or RealType ? "4.5" : "4"),
            ($"n % {divisor}", type, "1"),
            ($"divide(n,{divisor})", quotient, quotient is DoubleType or RealType ? "4.5" : "4"),
            ($"mod(n,{divisor})", type, "1"),
            ($"fdiv(n,{divisor})", floating, "4"),
            ($"fmod(n,{divisor})", floating, "1"),
            ($"log({divisor},n)", DoubleType, "3.169925001442312"),
            ("log10(n)", DoubleType, "0.9542425094393249"),
            ($"pow(n,{divisor})", DoubleType, "81"),
            ($"power({divisor},n)", DoubleType, "512"),
            ("sqrt(n)", DoubleType, "3"),
            ("cbrt(n)", DoubleType, "2.080083823051904"),
            ("log(n)", DoubleType, "0.9542425094393249"),
            ("log2(n)", DoubleType, "3.169925001442312"),
            ("ln(n)", DoubleType, "2.1972245773362196"),
        ];
        await CheckProjectionAsync(database, cases);
        var declared = await database.Current.QuerySql($"SELECT typeof(NULL::{type} // {divisor}) AS q", token).SingleAsync();
        await Assert.That(declared["q"]).IsEqualTo(quotient == RealType ? "FLOAT" : quotient);
        await CheckEdgesAsync(database, type);
    }

    /// <summary>Inspects nested arithmetic without evaluating the failing cast or the division.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NestedArithmeticTypes()
    {
        const string integer = "INTEGER";
        await GroupingAssertions.CheckAsync(
            "SELECT get_type((1 / 0) + 1), get_type((1 // 0) + 1), get_type((1 % 0) * 2), get_type((1 & CAST('bad' AS INTEGER)) + 1)",
            [[SqlLogicalType.Parse(DoubleType), SqlLogicalType.Parse(integer), SqlLogicalType.Parse(integer), SqlLogicalType.Parse(integer)]]);
    }

    /// <summary>Checks the combined floating example within an absolute tolerance.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CombinedRootsAndLogs()
    {
        const double tolerance = 1E-12;
        var row = await new Database().Current.QuerySql("SELECT cbrt(-8), sqrt(9), log(100), log2(8), ln(1)", CancellationToken.None).SingleAsync();
        double[] expected = [-2, 3, 2, 3, 0];
        var index = 0;
        foreach (var value in row.Values)
        {
            await Assert.That(Math.Abs((double)value! - expected[index]) <= tolerance).IsTrue();
            index++;
        }

        await Assert.That(index).IsEqualTo(expected.Length);
    }

    /// <summary>Checks empty, null and populated results.</summary>
    /// <param name="database">Fixture database.</param>
    /// <param name="cases">Expected result types and values.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckProjectionAsync(Database database, (string Expression, string Declaration, string Value)[] cases)
    {
        var token = CancellationToken.None;
        var expressions = new string[cases.Length];
        for (var index = 0; index < cases.Length; index++)
        {
            expressions[index] = $"{cases[index].Expression} AS c{index}";
        }

        var projection = string.Join(", ", expressions);
        var schema = await database.Current.QuerySql($"DESCRIBE SELECT {projection} FROM operands", token).ToArrayAsync();
        await Assert.That(schema.Length).IsEqualTo(cases.Length);
        await Assert.That(await database.Current.QuerySql($"SELECT {projection} FROM operands", token).ToArrayAsync()).IsEmpty();
        _ = await database.ExecuteSqlAsync("INSERT INTO operands VALUES (NULL),(9)", token);
        var missing = await database.Current.QuerySql($"SELECT {projection} FROM operands WHERE n IS NULL", token).SingleAsync();
        var values = await database.Current.QuerySql($"SELECT {projection} FROM operands WHERE n IS NOT NULL", token).SingleAsync();
        for (var index = 0; index < cases.Length; index++)
        {
            var item = cases[index];
            await Assert.That(schema[index]["column_type"]).IsEqualTo(item.Declaration).Because(item.Expression);
            await Assert.That(missing[$"c{index}"]).IsNull();
            var expected = await database.Current.QuerySql($"SELECT {item.Value}::{item.Declaration} AS v", token).SingleAsync();
            if (values[$"c{index}"] is double actual)
            {
                const double tolerance = 1E-12;
                await Assert.That(Math.Abs(actual - (double)expected["v"]!) <= tolerance).IsTrue();
            }
            else
            {
                await Assert.That(values[$"c{index}"]).IsEqualTo(expected["v"]).Because(item.Expression);
            }
        }
    }

    /// <summary>Checks domain errors, overflow and zero divisors.</summary>
    /// <param name="database">Fixture database.</param>
    /// <param name="type">Input declaration.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckEdgesAsync(Database database, string type)
    {
        var token = CancellationToken.None;
        await Assert.That(async () => await database.Current.QuerySql($"SELECT ln(0::{type})", token).SingleAsync()).Throws<ArgumentOutOfRangeException>();
        var edge = await database.Current.QuerySql($"SELECT pow(9::{type},999) AS big, 9::{type} / 0::{type} AS ratio, 9::{type} // 0::{type} AS q, 9::{type} % 0::{type} AS r", token).SingleAsync();
        await Assert.That(edge["big"]).IsEqualTo(double.PositiveInfinity);
        await Assert.That(edge["ratio"]).IsEqualTo(double.PositiveInfinity);
        if (type is RealType or DoubleType)
        {
            await Assert.That(double.IsPositiveInfinity(Convert.ToDouble(edge["q"], System.Globalization.CultureInfo.InvariantCulture))).IsTrue();
            await Assert.That(double.IsNaN(Convert.ToDouble(edge["r"], System.Globalization.CultureInfo.InvariantCulture))).IsTrue();
        }
        else
        {
            await Assert.That(edge["q"]).IsNull();
            await Assert.That(edge["r"]).IsNull();
        }
    }
}
