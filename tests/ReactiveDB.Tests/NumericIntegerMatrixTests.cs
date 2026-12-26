// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Numerics;

namespace ReactiveDB.Tests;

/// <summary>Per-input integer evidence for MATH-04, MATH-06 and MATH-16.</summary>
public sealed class NumericIntegerMatrixTests
{
    /// <summary>Expected factorial.</summary>
    private const int Factorial = 120;

    /// <summary>Expected coefficient.</summary>
    private const int Coefficient = 10;

    /// <summary>Expected divisor.</summary>
    private const int Divisor = 5;

    /// <summary>Expected multiple.</summary>
    private const int Multiple = 15;

    /// <summary>Expected population.</summary>
    private const int Population = 2;

    /// <summary>Expected union.</summary>
    private const int Union = 7;

    /// <summary>Expected exclusive.</summary>
    private const int Exclusive = 6;

    /// <summary>Byte Width.</summary>
    private const int ByteWidth = 8;

    /// <summary>Wide Width.</summary>
    private const int WideWidth = 128;

    /// <summary>Magnitude Bits.</summary>
    private const int MagnitudeBits = 129;

    /// <summary>Mixed Multiple.</summary>
    private const int MixedMultiple = 36;

    /// <summary>Result Column.</summary>
    private const string ResultColumn = "result";

    /// <summary>Checks exact values, null propagation and declarations independently of row availability.</summary>
    /// <param name="inputType">Integral operand declaration.</param>
    /// <param name="divisorType">GCD and LCM result declaration.</param>
    /// <param name="coefficientType">Factorial and binomial result declaration.</param>
    /// <param name="countType">Population-count result declaration.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("TINYINT", "BIGINT", "HUGEINT", "TINYINT")]
    [Arguments("UTINYINT", "BIGINT", "HUGEINT", "TINYINT")]
    [Arguments("SMALLINT", "BIGINT", "HUGEINT", "TINYINT")]
    [Arguments("USMALLINT", "BIGINT", "HUGEINT", "TINYINT")]
    [Arguments("INTEGER", "BIGINT", "HUGEINT", "TINYINT")]
    [Arguments("UINTEGER", "BIGINT", "HUGEINT", "TINYINT")]
    [Arguments("BIGINT", "BIGINT", "HUGEINT", "TINYINT")]
    [Arguments("UBIGINT", "BIGINT", "HUGEINT", "TINYINT")]
    [Arguments("HUGEINT", "HUGEINT", "HUGEINT", "SMALLINT")]
    [Arguments("UHUGEINT", "UHUGEINT", "BIGNUM", "SMALLINT")]
    [Arguments("BIGNUM", "BIGNUM", "BIGNUM", "INTEGER")]
    public async Task IntegralInputs(string inputType, string divisorType, string coefficientType, string countType)
    {
        (string Expression, string Declaration, int Expected)[] cases =
        [
            ("factorial(n)", coefficientType, Factorial),
            ("n!", coefficientType, Factorial),
            ($"binom(n,2::{inputType})", coefficientType, Coefficient),
            ($"binom(5::{inputType},n)", coefficientType, 1),
            ($"gcd(n,15::{inputType})", divisorType, Divisor),
            ($"gcd(15::{inputType},n)", divisorType, Divisor),
            ($"greatest_common_divisor(n,15::{inputType})", divisorType, Divisor),
            ($"lcm(n,3::{inputType})", divisorType, Multiple),
            ($"lcm(3::{inputType},n)", divisorType, Multiple),
            ($"least_common_multiple(n,3::{inputType})", divisorType, Multiple),
            ("bit_count(n)", countType, Population),
            ($"n & 3::{inputType}", inputType, 1),
            ($"3::{inputType} & n", inputType, 1),
            ($"n | 3::{inputType}", inputType, Union),
            ($"xor(n,3::{inputType})", inputType, Exclusive),
            ($"xor(3::{inputType},n)", inputType, Exclusive),
        ];
        foreach (var item in cases)
        {
            var database = new Database();
            var token = CancellationToken.None;
            _ = await database.ExecuteSqlAsync($"CREATE TABLE operands (n {inputType})", token);
            _ = await database.ExecuteSqlAsync($"CREATE TABLE result_empty AS SELECT {item.Expression} AS result FROM operands", token);
            await CheckDeclarationAsync(database, "result_empty", item.Declaration);
            var empty = await database.Current.QuerySql("SELECT result FROM result_empty", token).ToArrayAsync();
            await Assert.That(empty).IsEmpty();
            _ = await database.ExecuteSqlAsync("INSERT INTO operands VALUES (NULL)", token);
            _ = await database.ExecuteSqlAsync($"CREATE TABLE result_null AS SELECT {item.Expression} AS result FROM operands", token);
            await CheckDeclarationAsync(database, "result_null", item.Declaration);
            var missing = await database.Current.QuerySql("SELECT result FROM result_null", token).SingleAsync();
            await Assert.That(missing[ResultColumn]).IsNull();
            _ = await database.ExecuteSqlAsync("INSERT INTO operands VALUES (5)", token);
            _ = await database.ExecuteSqlAsync($"CREATE TABLE result_values AS SELECT {item.Expression} AS result FROM operands WHERE n IS NOT NULL", token);
            await CheckDeclarationAsync(database, "result_values", item.Declaration);
            var value = await database.Current.QuerySql("SELECT result FROM result_values", token).SingleAsync();
            await Assert.That(value[ResultColumn]).IsEqualTo(Box(item.Expected, item.Declaration));
        }

        var limit = coefficientType == "BIGNUM" ? "25206" : "34";
        await Assert.That(async () => await new Database().Current.QuerySql(
            $"SELECT factorial('{limit}'::{inputType})",
            CancellationToken.None).SingleAsync()).Throws<OverflowException>();
    }

    /// <summary>Checks the exact acceptance vectors, including typed negative values and extended promotions.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExactAcceptanceVectors()
    {
        await GroupingAssertions.CheckAsync(
            "SELECT factorial(0), factorial(5), gcd(-12,18), lcm(0,7), binom(5,2), 6&3, 6|3, xor(6,3), bit_count(-1::TINYINT)",
            [[(Int128)1, (Int128)Factorial, (long)Exclusive, 0L, (Int128)Coefficient, Population, Union, Divisor, (sbyte)ByteWidth]]);
        await GroupingAssertions.CheckAsync(
            "SELECT bit_count('340282366920938463463374607431768211455'::UHUGEINT), bit_count('680564733841876926926749214863536422911'::BIGNUM), "
            + "bit_count('-680564733841876926926749214863536422911'::BIGNUM)",
            [[(short)WideWidth, MagnitudeBits, MagnitudeBits]]);
        var value = await new Database().Current.QuerySql(
            "SELECT gcd(12::UHUGEINT,18::HUGEINT) AS g, lcm(12::HUGEINT,18::UHUGEINT) AS l, binom(200::BIGNUM,100) AS b, factorial(50::UHUGEINT) AS f",
            CancellationToken.None).SingleAsync();
        await Assert.That(value["g"]).IsEqualTo(new BigInteger(Exclusive));
        await Assert.That(value["l"]).IsEqualTo(new BigInteger(MixedMultiple));
        await Assert.That(value["b"]).IsEqualTo(BigInteger.Parse("90548514656103281165404177077484163874504589675413336841320", CultureInfo.InvariantCulture));
        await Assert.That(value["f"]).IsEqualTo(BigInteger.Parse("30414093201713378043612608166064768844377641568960512000000000000", CultureInfo.InvariantCulture));
    }

    /// <summary>Checks bit-string population-count metadata for empty and typed null input.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task BitStringAndUntypedNullCounts()
    {
        var database = new Database();
        var token = CancellationToken.None;
        _ = await database.ExecuteSqlAsync("CREATE TABLE operands (n BIT)", token);
        _ = await database.ExecuteSqlAsync("CREATE TABLE result_empty AS SELECT bit_count(n) AS result FROM operands", token);
        await CheckDeclarationAsync(database, "result_empty", "BIGINT");
        var empty = await database.Current.QuerySql("SELECT result FROM result_empty", token).ToArrayAsync();
        await Assert.That(empty).IsEmpty();
        _ = await database.ExecuteSqlAsync("INSERT INTO operands VALUES (NULL)", token);
        _ = await database.ExecuteSqlAsync("CREATE TABLE result_null AS SELECT bit_count(n) AS result FROM operands", token);
        await CheckDeclarationAsync(database, "result_null", "BIGINT");
        var missing = await database.Current.QuerySql("SELECT result FROM result_null", token).SingleAsync();
        await Assert.That(missing[ResultColumn]).IsNull();
        await GroupingAssertions.CheckAsync("SELECT bit_count(NULL), bit_count(NULL::BIT), bit_count('101'::BIT)", [[null, null, (long)Population]]);
    }

    /// <summary>Retains signed widths where negation fits and widens the unrepresentable minima.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NegatedWidths()
    {
        const sbyte bits = 16;
        const int tinyMagnitude = 128;
        const int smallMagnitude = 32_768;
        await GroupingAssertions.CheckAsync(
            "SELECT bit_count(-1::SMALLINT), -('-128'::TINYINT), -('-32768'::SMALLINT)",
            [[bits, tinyMagnitude, smallMagnitude]]);
    }

    /// <summary>Checks overflow independently of each successful narrow or wide divisor result.</summary>
    /// <param name="expression">Out-of-range mathematical expression.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("factorial(34)")]
    [Arguments("binom(200::HUGEINT,100::HUGEINT)")]
    [Arguments("lcm('9223372036854775807'::BIGINT,2::BIGINT)")]
    [Arguments("gcd('-9223372036854775808'::BIGINT,0::BIGINT)")]
    [Arguments("lcm('170141183460469231731687303715884105727'::HUGEINT,2::HUGEINT)")]
    [Arguments("gcd('-170141183460469231731687303715884105728'::HUGEINT,0::HUGEINT)")]
    [Arguments("lcm('340282366920938463463374607431768211455'::UHUGEINT,2::UHUGEINT)")]
    [Arguments("1::TINYINT << 7::TINYINT")]
    [Arguments("1::UTINYINT << 8::UTINYINT")]
    [Arguments("1::SMALLINT << 15::SMALLINT")]
    [Arguments("1::USMALLINT << 16::USMALLINT")]
    [Arguments("1::INTEGER << 31::INTEGER")]
    [Arguments("1::UINTEGER << 32::UINTEGER")]
    [Arguments("1::BIGINT << 63::BIGINT")]
    [Arguments("1::UBIGINT << 64::UBIGINT")]
    [Arguments("1::HUGEINT << 127::HUGEINT")]
    [Arguments("1::UHUGEINT << 128::UHUGEINT")]
    [Arguments("1::BIGNUM << 332193::BIGNUM")]
    public async Task CheckedOverflow(string expression) =>
        await Assert.That(async () => await new Database().Current.QuerySql($"SELECT {expression}", CancellationToken.None).SingleAsync()).Throws<OverflowException>();

    /// <summary>Checks result declarations through the catalog without sampling values.</summary>
    /// <param name="database">Fixture database.</param>
    /// <param name="table">Materialized projection.</param>
    /// <param name="expected">Required declaration.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task CheckDeclarationAsync(Database database, string table, string expected)
    {
        var row = await database.Current.QuerySql($"DESCRIBE {table}", CancellationToken.None).SingleAsync();
        await Assert.That(row["column_type"]).IsEqualTo(expected);
    }

    /// <summary>Produces the expected carrier independently of the SQL operation.</summary>
    /// <param name="value">Small exact result.</param>
    /// <param name="declaration">Required SQL carrier.</param>
    /// <returns>Boxed expected value.</returns>
    private static object Box(int value, string declaration) => declaration switch
    {
        "TINYINT" => (object)(sbyte)value,
        "UTINYINT" => (byte)value,
        "SMALLINT" => (short)value,
        "USMALLINT" => (ushort)value,
        "INTEGER" => value,
        "UINTEGER" => (uint)value,
        "BIGINT" => (long)value,
        "UBIGINT" => (ulong)value,
        "HUGEINT" => (Int128)value,
        "UHUGEINT" => (UInt128)value,
        _ => new BigInteger(value),
    };
}
