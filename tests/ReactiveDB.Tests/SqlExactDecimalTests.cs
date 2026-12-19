// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text.Json;

namespace ReactiveDB.Tests;

/// <summary>Exercises the SQL fixed-point domain beyond CLR decimal.</summary>
public sealed class SqlExactDecimalTests
{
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

    /// <summary>Rejects scales that cannot be bound as a valid constant integer.</summary>
    /// <param name="sql">Query with an invalid scale argument.</param>
    /// <returns>Asynchronous assertion completion.</returns>
    [Test]
    [Arguments("SELECT decimal_division(1, 2, i) FROM range(1) r(i)")]
    [Arguments("SELECT decimal_division(1, 2, 39)")]
    public async Task InvalidDivisionScale(string sql) =>
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync()).Throws<FormatException>();

    /// <summary>Checks key equality across numeric carriers and different scales.</summary>
    /// <returns>Asynchronous assertion completion.</returns>
    [Test]
    public async Task ExactKeysAgreeWithClrAndWideIntegers()
    {
        const int precision = SqlExactDecimal.MaximumPrecision;
        const int cents = 2;
        const decimal small = 1.20M;
        var one = (SqlExactDecimal)SqlCast.FixedPoint(precision, precision - 1)("1")!;
        var another = (SqlExactDecimal)SqlCast.FixedPoint(precision, precision - cents)("1")!;
        await Assert.That(SqlCast.FixedPoint(precision, cents)("1.20")).IsEqualTo(small);
        await Assert.That(SqlComparison.Compare(one, 1M)).IsEqualTo(0);
        await Assert.That(SqlNumericKeys.Hash(one)).IsEqualTo(SqlNumericKeys.Hash(1M));
        await Assert.That(SqlNumericKeys.Fingerprint(one)).IsEqualTo(SqlNumericKeys.Fingerprint(another));
        var wide = Int128.Parse("99999999999999999999999999999999999999", CultureInfo.InvariantCulture);
        var exact = SqlCast.FixedPoint(precision, 0)(wide)!;
        await Assert.That(SqlComparison.Compare(exact, wide)).IsEqualTo(0);
        await Assert.That(SqlNumericKeys.Hash(exact)).IsEqualTo(SqlNumericKeys.Hash(wide));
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
        await Assert.That(() => SqlTableStorage.Read(entry.RootElement, CancellationToken.None)).Throws<InvalidDataException>();
    }
}
