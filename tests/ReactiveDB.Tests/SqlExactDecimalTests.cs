// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text.Json;

namespace ReactiveDB.Tests;

/// <summary>Exercises the SQL fixed-point domain beyond CLR decimal.</summary>
public sealed class SqlExactDecimalTests
{
    /// <summary>Boundary, rounding, null, untyped-operand and key cases outside the CLR decimal domain.</summary>
    private static readonly (string Sql, object? Expected)[] Boundaries =
    [
        ("SELECT CAST(1e30 AS DECIMAL(38,0))::VARCHAR", "1000000000000000019884624838656"),
        ("SELECT CAST(-1e30 AS DECIMAL(38,0))::VARCHAR", "-1000000000000000019884624838656"),
        ("SELECT CAST(1.5::DOUBLE AS DECIMAL(38,2))::VARCHAR", "1.50"),
        ("SELECT CAST(1e10::DOUBLE AS DECIMAL(38,20))::VARCHAR", "10000000000.00000000000000000000"),
        ("SELECT CAST(1e-30::DOUBLE AS DECIMAL(38,28))::VARCHAR", "0.0000000000000000000000000000"),
        ("SELECT CAST(0.0::DOUBLE AS DECIMAL(38,2))::VARCHAR", "0.00"),
        ("SELECT CAST(0.5::DOUBLE AS DECIMAL(38,30))::VARCHAR", "0.500000000000000000000000000000"),
        ("SELECT CAST(-0.5::REAL AS DECIMAL(38,30))::VARCHAR", "-0.500000000000000000000000000000"),
        ("SELECT CAST('12345678901234567890123456789012345678901234567890123456789012345678901234567890e-78' AS DECIMAL(38,0))::VARCHAR", "12"),
        ("SELECT TRY_CAST('' AS DECIMAL(10,2))", null),
        ("SELECT TRY_CAST('1e' AS DECIMAL(10,2))", null),
        ("SELECT TRY_CAST('1e+' AS DECIMAL(10,2))", null),
        ("SELECT TRY_CAST('1ex' AS DECIMAL(10,2))", null),
        ("SELECT TRY_CAST('.' AS DECIMAL(10,2))", null),
        ("SELECT TRY_CAST('a1' AS DECIMAL(10,2))", null),
        ("SELECT TRY_CAST('1.a' AS DECIMAL(10,2))", null),
        ("SELECT TRY_CAST('e5' AS DECIMAL(10,2))", null),
        ("SELECT CAST(true AS DECIMAL(3,0))::VARCHAR", "1"),
        ("SELECT TRY_CAST(DATE '2024-01-01' AS DECIMAL(10,2))", null),
        ("SELECT TRY_CAST(12345678901234567890123456789012345678::DECIMAL(38,0) AS BIGINT)", null),
        ("SELECT TRY_CAST(-12345678901234567890123456789012345678::DECIMAL(38,0) AS BIGINT)", null),
        ("SELECT CAST(-12345678901234567890123456789012345678::DECIMAL(38,0) AS HUGEINT)::VARCHAR", "-12345678901234567890123456789012345678"),
        ("SELECT CAST('0.12345678901234567890123456789012345678'::DECIMAL(38,38) AS BOOLEAN)", true),
        ("SELECT CAST(0::DECIMAL(38,30) AS BOOLEAN)", false),
        ("SELECT abs('-1000000000000000000000000000000000002.5'::DECIMAL(38,1))::VARCHAR", "1000000000000000000000000000000000002.5"),
        ("SELECT floor('-1000000000000000000000000000000000002.5'::DECIMAL(38,1))::VARCHAR", "-1000000000000000000000000000000000003"),
        ("SELECT ceil('1000000000000000000000000000000000002.0'::DECIMAL(38,1))::VARCHAR", "1000000000000000000000000000000000002"),
        ("SELECT even('1000000000000000000000000000000000002.5'::DECIMAL(38,1))::VARCHAR", "1000000000000000000000000000000000004"),
        ("SELECT even('-1000000000000000000000000000000000001.5'::DECIMAL(38,1))::VARCHAR", "-1000000000000000000000000000000000002"),
        ("SELECT even('-1000000000000000000000000000000000002.0'::DECIMAL(38,1))::VARCHAR", "-1000000000000000000000000000000000002"),
        ("SELECT sign('1000000000000000000000000000000000002.5'::DECIMAL(38,1))", (sbyte)1),
        ("SELECT sign('-1000000000000000000000000000000000002.5'::DECIMAL(38,1))", (sbyte)-1),
        ("SELECT sign(0::DECIMAL(38,30))", (sbyte)0),
        ("SELECT nextafter('1e-30'::DECIMAL(38,30), 1)", 1.0000000000000003E-30),
        ("SELECT round('1.5'::DECIMAL(38,30), 31)::VARCHAR", "1.500000000000000000000000000000"),
        ("SELECT typeof(-12345678901234567890.123456789012345678)", "DECIMAL(38,18)"),
        ("SELECT NULL + 1.5", null),
        ("SELECT typeof(NULL + 1.5)", "DECIMAL(3,1)"),
        ("SELECT typeof(1.5 * NULL)", "DECIMAL(4,2)"),
        ("SELECT v + 1::DECIMAL(38,2) FROM (VALUES (NULL)) t(v)", null),
        ("SELECT 1::DECIMAL(38,2) - v FROM (VALUES (NULL)) t(v)", null),
        ("SELECT v % w FROM (VALUES (10::DECIMAL(38,2), 0::DECIMAL(38,2))) t(v, w)", null),
        ("SELECT (v % 3)::VARCHAR FROM (VALUES ('12345678901234567890.123456789012345678'::DECIMAL(38,18))) t(v)", "0.123456789012345678"),
        ("SELECT decimal_division(NULL, 2)", null),
        ("SELECT decimal_division(1, NULL)", null),
        ("SELECT decimal_division(1.23456, 1, 2)::VARCHAR", "1.23"),
        ("SELECT list_transform([1::HUGEINT], x -> x + 1.5)[1]::VARCHAR", "2.5"),
        ("SELECT list_transform([1::HUGEINT], x -> 1.5 - x)[1]::VARCHAR", "0.5"),
        ("SELECT list_transform([1.5], x -> x / 2::HUGEINT)[1]", 0.75),
        ("SELECT list_transform([1.5], x -> x // 2::HUGEINT)[1]", 0.75),
        ("SELECT list_transform(['1e-30'::DECIMAL(38,30)], x -> x // 2)[1]", 5E-31),
        ("SELECT list_transform(['1e-30'::DECIMAL(38,30)], x -> x + 1.5::DOUBLE)[1]", 1.5),
        ("SELECT list_transform(['1e-30'::DECIMAL(38,30)], x -> 1.5::DOUBLE * x)[1]", 1.5000000000000001E-30),
        ("SELECT list_transform(['1e-30'::DECIMAL(38,30)], x -> x + 1)[1]::VARCHAR", "1.000000000000000000000000000001"),
        ("SELECT list_transform(['1e-30'::DECIMAL(38,30)], x -> 1 % (x - x))[1]", null),
        ("SELECT list_transform([5], x -> x % 0::DECIMAL(38,30))[1]", null),
        ("SELECT list_transform(['12345678901234567890.123456789012345678'::DECIMAL(38,18)], x -> x % 0)[1]", null),
        ("SELECT list_transform(['12345678901234567890.123456789012345678'::DECIMAL(38,18)], x -> 7 % x)[1]::VARCHAR", "7.000000000000000000"),
        ("SELECT '12345678901234567890.123456789012345678'::DECIMAL(38,18) < 'Infinity'::DOUBLE", true),
        ("SELECT '12345678901234567890.123456789012345678'::DECIMAL(38,18) < '-Infinity'::DOUBLE", false),
        ("SELECT '12345678901234567890.123456789012345678'::DECIMAL(38,18) < 1e30::DOUBLE", true),
        ("SELECT '12345678901234567890.123456789012345678'::DECIMAL(38,18) > -1e30::DOUBLE", true),
        ("SELECT '12345678901234567890.123456789012345678'::DECIMAL(38,18) = 1.5::DOUBLE", false),
        ("SELECT 1.5 < '12345678901234567890.123456789012345678'::DECIMAL(38,18)", true),
        ("SELECT count(DISTINCT v) FROM (VALUES ('0.1'::DECIMAL(38,30)), ('0.10'::DECIMAL(38,30)), ('0.2'::DECIMAL(38,30))) t(v)", 2L),
        ("SELECT count(DISTINCT v) FROM (VALUES ('1234567890123456789012345678901.5'::DECIMAL(38,1)), ('1234567890123456789012345678901.50'::DECIMAL(38,1))) t(v)", 1L),
        ("SELECT count(DISTINCT v) FROM (VALUES ('1234567890123456789012345678901'::DECIMAL(38,0)), ('1234567890123456789012345678902'::DECIMAL(38,0))) t(v)", 2L),
        ("SELECT approx_count_distinct(v) FROM (VALUES ('0.1'::DECIMAL(38,30)), ('0.10'::DECIMAL(38,30)), ('0.2'::DECIMAL(38,30))) t(v)", 2L),
        ("SELECT approx_count_distinct(v) FROM (VALUES ('1234567890123456789012345678901.5'::DECIMAL(38,1)), ('1234567890123456789012345678901.5'::DECIMAL(38,1))) t(v)", 1L),
        ("SELECT to_json(MAP {'12345678901234567890.123456789012345678'::DECIMAL(38,18): 1})", "{\"12345678901234567890.123456789012345678\":1}"),
        ("SELECT typeof([1.5, 12345678901234567890.123456789012345678])", "DECIMAL(38,18)[]"),
        ("SELECT typeof([12345678901234567890.123456789012345678, 1.5])", "DECIMAL(38,18)[]"),
        ("SELECT 10::DECIMAL(38,2) % 0::DECIMAL(38,2)", null),
        ("SELECT CAST(5e-324::DOUBLE AS DECIMAL(38,38))::VARCHAR", "0.00000000000000000000000000000000000000"),
        ("SELECT CAST([1.5] AS DECIMAL(10,2)[]) + NULL", null),
    ];

    /// <summary>Supplies boundary cases to the data-driven test.</summary>
    /// <returns>SQL queries and expected scalar results.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public static IEnumerable<(string Sql, object? Expected)> BoundaryCases() => Boundaries;

    /// <summary>Checks exact SQL casts, arithmetic, and rounding at domain boundaries.</summary>
    /// <param name="sql">Scalar SQL query.</param>
    /// <param name="expected">Expected SQL result.</param>
    /// <returns>Asynchronous assertion completion.</returns>
    [Test]
    [Arguments("SELECT 99999999999999999999999999999999999999::VARCHAR", "99999999999999999999999999999999999999")]
    [Arguments("SELECT '99999999999999999999999999999999999999'::NUMERIC(38)::VARCHAR", "99999999999999999999999999999999999999")]
    [Arguments("SELECT '-5e-39'::DECIMAL(38,38)::VARCHAR", "-0.00000000000000000000000000000000000001")]
    [Arguments("SELECT TRY_CAST('9.995' AS DECIMAL(3,2))", null)]
    [Arguments("SELECT TRY_CAST('9.99999999999999999999999999999999999995' AS DECIMAL(38,37))", null)]
    [Arguments("SELECT TRY_CAST('1e1000000000' AS DECIMAL(38,0))", null)]
    [Arguments("SELECT TRY_CAST('1e-1000000000' AS DECIMAL(38,3))::VARCHAR", "0.000")]
    [Arguments("SELECT TRY_CAST('NaN'::DOUBLE AS DECIMAL(38,0))", null)]
    [Arguments("SELECT '1.0000000000000000000000000000000000001'::DECIMAL(38,37)::INTEGER", 1)]
    [Arguments("SELECT '1.20'::DECIMAL(38,2)::VARCHAR", "1.20")]
    [Arguments("SELECT ('10000000000000000000000000000000000000'::DECIMAL(38,0) + 1)::VARCHAR", "10000000000000000000000000000000000001")]
    [Arguments("SELECT ('10000000000000000000000000000000000000'::DECIMAL(38,0) - '9999999999999999999999999999999999999'::DECIMAL(38,0))::VARCHAR", "1")]
    [Arguments("SELECT multiply(10000000000000000000::DECIMAL(20,0), 999999999999999999::DECIMAL(18,0))::VARCHAR", "9999999999999999990000000000000000000")]
    [Arguments("SELECT ('1e-38'::DECIMAL(38,38) * 0.5::DECIMAL(1,1))::VARCHAR", "0.00000000000000000000000000000000000001")]
    [Arguments("SELECT mod(-10000000000000000000000000000000000001::DECIMAL(38,0), 10)::VARCHAR", "-1")]
    [Arguments("SELECT TRY(99999999999999999999999999999999999999::DECIMAL(38,0) + 1)", null)]
    [Arguments("SELECT 0.00000000000000000000000000000000000001::DECIMAL(38,38) / 2", 5e-39)]
    [Arguments("SELECT decimal_division(10.00, 4.00)::VARCHAR", "2.500000")]
    [Arguments("SELECT decimal_division(-25, 10, 0)::VARCHAR", "-2")]
    [Arguments("SELECT decimal_division(35, 10, 0)::VARCHAR", "4")]
    [Arguments("SELECT decimal_division(1, 3, 38)::VARCHAR", "0.33333333333333333333333333333333333333")]
    [Arguments("SELECT decimal_division(1, 3, 1 + 1)::VARCHAR", "0.33")]
    [Arguments("SELECT get_type(decimal_division(NULL, 3, 38))::VARCHAR", "DECIMAL(38,38)")]
    [Arguments("SELECT round_even('1000000000000000000000000000000000002.5'::DECIMAL(38,1), 0)::VARCHAR", "1000000000000000000000000000000000002")]
    [Arguments("SELECT ceil('1000000000000000000000000000000000002.1'::DECIMAL(38,1))::VARCHAR", "1000000000000000000000000000000000003")]
    [Arguments("SELECT decimal_average(v)::VARCHAR FROM (VALUES (10000000000000000000000000000000000000),(10000000000000000000000000000000000002)) t(v)", "10000000000000000000000000000000000001")]
    public async Task Evaluate(string sql, object? expected)
    {
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row.Count).IsEqualTo(1);
        foreach (var value in row.Values)
        {
            await Assert.That(value).IsEqualTo(expected);
        }
    }

    /// <summary>Checks casts, arithmetic, rounding, comparisons and grouping beyond the CLR decimal domain.</summary>
    /// <param name="sql">Scalar SQL query.</param>
    /// <param name="expected">Expected SQL result.</param>
    /// <returns>Asynchronous assertion completion.</returns>
    [Test]
    [MethodDataSource(nameof(BoundaryCases))]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task EvaluatesBoundaries(string sql, object? expected) => Evaluate(sql, expected);

    /// <summary>Rejects literals beyond the decimal domain, malformed decimal operands and nonconstant or out-of-range division scales.</summary>
    /// <param name="sql">Query with an invalid decimal input.</param>
    /// <returns>Asynchronous assertion completion.</returns>
    [Test]
    [Arguments("SELECT 0.123456789012345678901234567890123456789")]
    [Arguments("SELECT CAST(12345678901234567890123456789012345678::DECIMAL(38,0) AS BIGINT)")]
    [Arguments("SELECT decimal_division(1)")]
    [Arguments("SELECT decimal_division(1, 2, 3, 4)")]
    [Arguments("SELECT decimal_division(1, 2, 1.5)")]
    [Arguments("SELECT decimal_division(1, 2, 2::DECIMAL(38,0))")]
    [Arguments("SELECT decimal_division(1.5::DOUBLE, 2)")]
    [Arguments("SELECT decimal_division(1, 2, i) FROM range(1) r(i)")]
    [Arguments("SELECT decimal_division(1, 2, 39)")]
    public async Task InvalidDecimalInput(string sql) =>
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync()).Throws<FormatException>();

    /// <summary>Reports exact division by zero instead of returning an approximate infinity.</summary>
    /// <returns>Asynchronous assertion completion.</returns>
    [Test]
    public async Task DecimalDivisionByZero() =>
        await Assert.That(static async () => await new Database().Current.QuerySql("SELECT decimal_division(1, 0)", CancellationToken.None).SingleAsync())
            .Throws<DivideByZeroException>();

    /// <summary>Checks key equality across numeric carriers and different scales.</summary>
    /// <returns>Asynchronous assertion completion.</returns>
    [Test]
    public async Task ExactKeysAgreeWithClrAndWideIntegers()
    {
        const int precision = SqlExactDecimal.MaximumPrecision;
        const int cents = 2;
        const decimal small = 1.20M;
        var one = (ExactDecimal)SqlCast.FixedPoint(precision, precision - 1)("1")!;
        var another = (ExactDecimal)SqlCast.FixedPoint(precision, precision - cents)("1")!;
        await Assert.That(SqlCast.FixedPoint(precision, cents)("1.20")).IsEqualTo(small);
        await Assert.That(SqlComparison.Compare(one, 1M)).IsEqualTo(0);
        await Assert.That(SqlNumericKeys.Hash(one)).IsEqualTo(SqlNumericKeys.Hash(1M));
        await Assert.That(SqlNumericKeys.Fingerprint(one)).IsEqualTo(SqlNumericKeys.Fingerprint(another));
        var wide = Int128.Parse("99999999999999999999999999999999999999", CultureInfo.InvariantCulture);
        var exact = SqlCast.FixedPoint(precision, 0)(wide)!;
        await Assert.That(SqlComparison.Compare(exact, wide)).IsEqualTo(0);
        await Assert.That(SqlNumericKeys.Hash(exact)).IsEqualTo(SqlNumericKeys.Hash(wide));
        const decimal tenth = 0.1M;
        await Assert.That(SqlNumericKeys.Hash(SqlCast.FixedPoint(precision, precision - cents)("0.1")!)).IsEqualTo(SqlNumericKeys.Hash(tenth));
        const string wideFraction = "1234567890123456789012345678901.5";
        await Assert.That(SqlNumericKeys.Hash(SqlCast.FixedPoint(precision, 1)(wideFraction)!))
            .IsEqualTo(SqlNumericKeys.Hash(SqlCast.FixedPoint(precision, cents)(wideFraction)!));
    }

    /// <summary>Checks persisted exact values across journal replay and a checkpoint.</summary>
    /// <returns>Asynchronous assertion completion.</returns>
    [Test]
    public async Task JournalAndCheckpointPreserveExactKeysAndNestedScale()
    {
        const string exact = "99999999999999999999999999999999999999";
        const string fraction = "0.00000000000000000000000000000000000001";
        var directory = Directory.CreateDirectory(Path.Combine(Directory.GetCurrentDirectory(), $"decimal-{Guid.NewGuid():N}"));
        var path = Path.Combine(directory.FullName, "exact.dbrx");
        var token = CancellationToken.None;
        try
        {
            await using (var opened = await DatabaseFile.OpenAsync(path, new(), token))
            {
                _ = await opened.ExecuteSqlAsync("CREATE TABLE fixture (id DECIMAL(38,0) PRIMARY KEY, v DECIMAL(38,38)[])", token);
                _ = await opened.ExecuteSqlAsync($"INSERT INTO fixture VALUES ({exact}, CAST(['{fraction}', NULL] AS DECIMAL(38,38)[]))", token);
            }

            await using (var replayed = await DatabaseFile.OpenAsync(path, new(), token))
            {
                await Verify(replayed.Current);
                await replayed.CheckpointAsync(token);
            }

            await using var reopened = await DatabaseFile.OpenAsync(path, new(), token);
            await Verify(reopened.Current);
        }
        finally
        {
            directory.Delete(recursive: true);
        }

        static async Task Verify(DatabaseSnapshot snapshot)
        {
            var row = await snapshot.QuerySql($"SELECT v[1]::VARCHAR AS payload, v[2] IS NULL AS missing FROM fixture WHERE id = {exact}", CancellationToken.None).SingleAsync();
            await Assert.That(row["payload"]).IsEqualTo(fraction);
            await Assert.That((bool)row["missing"]!).IsTrue();
        }
    }

    /// <summary>Rejects exact decimal cells with unknown versions or invalid dimensions.</summary>
    /// <param name="version">Stored decimal codec version.</param>
    /// <param name="coefficient">Serialized coefficient.</param>
    /// <param name="scale">Stored fractional scale.</param>
    /// <returns>Asynchronous assertion completion.</returns>
    [Test]
    [Arguments(2, "99999999999999999999999999999999999999", 0)]
    [Arguments(1, "100000000000000000000000000000000000000", 0)]
    [Arguments(1, "99999999999999999999999999999999999999", 39)]
    [Arguments(1, "99999999999999999999999999999999999999", 1)]
    public async Task InvalidStoredDecimalIsRejected(int version, string coefficient, int scale)
    {
        using var entry = JsonDocument.Parse(string.Create(CultureInfo.InvariantCulture, $$"""
            ["fixture","v DECIMAL(38,0)",0,[[1,{"$decimal":{{version}},"coefficient":"{{coefficient}}","scale":{{scale}}}]]]
            """));
        await Assert.That(() => SqlTableStorage.Read(entry.RootElement, false, CancellationToken.None)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects exact decimal cells with missing or malformed scales or a nondecimal declaration.</summary>
    /// <param name="declaration">Stored column declaration.</param>
    /// <param name="cell">Encoded exact decimal cell.</param>
    /// <returns>Asynchronous assertion completion.</returns>
    [Test]
    [Arguments("v VARCHAR", """{"$decimal":1,"coefficient":"99999999999999999999999999999999999999","scale":0}""")]
    [Arguments("v DECIMAL(38,0)", """{"$decimal":1,"coefficient":"99999999999999999999999999999999999999"}""")]
    [Arguments("v DECIMAL(38,0)", """{"$decimal":1,"coefficient":"99999999999999999999999999999999999999","scale":"0"}""")]
    [Arguments("v DECIMAL(38,0)", """{"$decimal":1,"coefficient":"99999999999999999999999999999999999999","scale":0.5}""")]
    [Arguments("v DECIMAL(38,0)", """{"$decimal":1,"coefficient":"99999999999999999999999999999999999999","scale":-1}""")]
    public async Task MalformedStoredDecimalIsRejected(string declaration, string cell)
    {
        using var entry = JsonDocument.Parse($"""["fixture","{declaration}",0,[[1,{cell}]]]""");
        await Assert.That(() => SqlTableStorage.Read(entry.RootElement, false, CancellationToken.None)).Throws<InvalidDataException>();
    }
}
