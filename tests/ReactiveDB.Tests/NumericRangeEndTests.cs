// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks reductions at the ends of the numeric ranges.</summary>
public sealed class NumericRangeEndTests
{
    /// <summary>Partial sums may leave the range when the result does not. The middle of two decimals with 38 digits is exact, or rounded to a digit that fits.</summary>
    /// <param name="expression">SQL expressions.</param>
    /// <param name="expected">Result cells.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("sum(v) FROM (VALUES ('170141183460469231731687303715884105726'::HUGEINT), (1::HUGEINT)) t(v)", "170141183460469231731687303715884105727")]
    [Arguments("sum(v) FROM (VALUES ('170141183460469231731687303715884105726'::HUGEINT), (2::HUGEINT), (-1::HUGEINT)) t(v)", "170141183460469231731687303715884105727")]
    [Arguments("avg(v) FROM (VALUES ('170141183460469231731687303715884105726'::HUGEINT), ('170141183460469231731687303715884105726'::HUGEINT)) t(v)", "1.7014118346046923E+38")]
    [Arguments("avg(v) FROM (VALUES ('-170141183460469231731687303715884105728'::HUGEINT), (-1::HUGEINT)) t(v)", "-8.507059173023462E+37")]
    [Arguments("sum(v) FROM (VALUES (99999999999999999999999999999999999999::DECIMAL(38,0)), (5::DECIMAL(38,0)), (-6::DECIMAL(38,0))) t(v)", "99999999999999999999999999999999999998")]
    [Arguments("avg(v) FROM (VALUES (99999999999999999999999999999999999999::DECIMAL(38,0)), (99999999999999999999999999999999999999::DECIMAL(38,0))) t(v)", "1E+38")]
    [Arguments("sum(v) AS s, avg(v) AS a FROM (VALUES (1.7e308::DOUBLE), (1.7e308::DOUBLE)) t(v)", "Infinity,1.7E+308")]
    [Arguments("sum(v) AS s FROM (VALUES (1.7e308::DOUBLE), (1e308::DOUBLE), (-1e308::DOUBLE)) t(v)", "1.7E+308")]
    [Arguments("sum(v) AS s, avg(v) AS a FROM (VALUES (7e28::DOUBLE), (7e28::DOUBLE)) t(v)", "1.4E+29,7E+28")]
    [Arguments(
        "median(v) FROM (VALUES (99999999999999999999999999999999999999::DECIMAL(38,0)), (99999999999999999999999999999999999997::DECIMAL(38,0))) t(v)",
        "99999999999999999999999999999999999998")]
    [Arguments(
        "median(v) FROM (VALUES (99999999999999999999999999999999999999::DECIMAL(38,0)), (99999999999999999999999999999999999998::DECIMAL(38,0))) t(v)",
        "99999999999999999999999999999999999998")]
    [Arguments("median(v) FROM (VALUES (-99999999999999999999999999999999999999::DECIMAL(38,0)), (99999999999999999999999999999999999999::DECIMAL(38,0))) t(v)", "0")]
    [Arguments("median(v) FROM (VALUES (99999999999999999999999999999999999999::DECIMAL(38,0))) t(v)", "99999999999999999999999999999999999999")]
    [Arguments(
        "quantile_cont(v, 0.25) FROM (VALUES (99999999999999999999999999999999999999::DECIMAL(38,0)), (99999999999999999999999999999999999995::DECIMAL(38,0))) t(v)",
        "99999999999999999999999999999999999996")]
    [Arguments(
        "mad(v) FROM (VALUES (99999999999999999999999999999999999999::DECIMAL(38,0)), (99999999999999999999999999999999999996), (99999999999999999999999999999999999991)) t(v)",
        "3")]
    [Arguments("mad(v) FROM (VALUES (0.00000000000000000000000000001::DECIMAL(38,29)), (0.5::DECIMAL(38,1))) t(v)", "0.249999999999999999999999999995")]
    [Arguments("median(v) FROM (VALUES (0.1::DECIMAL(38,1)), (0.2::DECIMAL(38,1))) t(v)", "0.15")]
    public async Task ResultsKeepEveryDigit(string expression, string expected) =>
        await Assert.That(await QueryAnswers.ReadAsync($"SELECT {expression}")).IsEqualTo(expected);

    /// <summary>A final sum outside its type is an error.</summary>
    /// <param name="expression">SQL expressions.</param>
    /// <param name="expected">Part of the error.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("sum(v) FROM (VALUES ('170141183460469231731687303715884105726'::HUGEINT), (2::HUGEINT)) t(v)", "too large")]
    [Arguments("sum(v) FROM (VALUES ('-170141183460469231731687303715884105728'::HUGEINT), (-1::HUGEINT)) t(v)", "too large")]
    [Arguments("sum(v) FROM (VALUES (99999999999999999999999999999999999999::DECIMAL(38,0)), (1::DECIMAL(38,0))) t(v)", "exceeds")]
    [Arguments("avg(v) FROM (VALUES ('NaN'::DOUBLE), (1::DOUBLE)) t(v)", "NaN")]
    public async Task ResultsOutsideTheRangeFail(string expression, string expected)
    {
        var error = await Assert.That(async () => await QueryAnswers.ReadAsync($"SELECT {expression}")).Throws<OverflowException>();
        await Assert.That(error!.Message).Contains(expected);
    }

    /// <summary>A call without an input or with an invalid fraction is an error.</summary>
    /// <param name="expression">SQL expressions.</param>
    /// <param name="expected">Part of the error.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("median() FROM (VALUES (1::DECIMAL(38,0))) t(v)", "")]
    [Arguments("quantile_cont(v, 2) FROM (VALUES (99999999999999999999999999999999999999::DECIMAL(38,0))) t(v)", "")]
    public async Task MedianRejectsMissingInput(string expression, string expected)
    {
        var error = await Assert.That(async () => await QueryAnswers.ReadAsync($"SELECT {expression}")).Throws<FormatException>();
        await Assert.That(error!.Message).Contains(expected);
    }

    /// <summary>Stored values keep a sum whose decimal subtotal leaves the decimal range, also in groups and in sliding frames.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task StoredDoublesSumBeyondTheDecimalRange()
    {
        var database = await QueryAnswers.CreateAsync(
            "CREATE TABLE d (id INTEGER, g INTEGER, v DOUBLE)",
            "INSERT INTO d VALUES (1, 1, 7e28), (2, 1, 7e28), (3, 1, 7e28), (4, 2, 0), (5, 2, 0), (6, 2, 1)");
        await Assert.That(await QueryAnswers.ReadAsync(database, "SELECT sum(v), avg(v) AS a FROM d")).IsEqualTo("2.1E+29,3.5E+28");
        await Assert.That(await QueryAnswers.ReadAsync(database, "SELECT g, sum(v) AS s FROM d GROUP BY g ORDER BY g")).IsEqualTo("1,2.1E+29|2,1");
        await Assert.That(await QueryAnswers.ReadAsync(database, "SELECT sum(v) OVER (ORDER BY id ROWS BETWEEN 2 PRECEDING AND CURRENT ROW) AS s FROM d"))
            .IsEqualTo("69999999999999999280861413376|1.4E+29|2.1E+29|1.4E+29|7E+28|1");
    }

    /// <summary>A total beyond the 128-bit range keeps a fraction that decimal inputs add.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MixedTotalsKeepTheirFraction()
    {
        const decimal fraction = 0.5M;
        object[] inputs = [Int128.MaxValue, Int128.MaxValue, fraction, -Int128.MaxValue, -Int128.MaxValue, (Int128)1];
        var columns = new Dictionary<string, Func<object, object?>> { ["v"] = static row => row };
        var row = await inputs.ToAsyncEnumerable().QuerySql("SELECT sum(v) AS s FROM inputs", columns).SingleAsync();
        await Assert.That(row["s"]).IsEqualTo(1 + fraction);
    }
}
