// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies bars with extended integer operands.</summary>
public sealed class SqlExtendedBarTests
{
    /// <summary>Result column name.</summary>
    private const string Result = "result";

    /// <summary>Number of digits in a value exceeding the double range.</summary>
    private const int HugeDigits = 400;

    /// <summary>Renders each wide integer argument position.</summary>
    /// <param name="expression">Bar expression.</param>
    /// <param name="expected">Expected rendered bar.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("bar(5::UHUGEINT, 0, 10, 4)", "██  ")]
    [Arguments("bar(5::BIGNUM, 0, 10, 4.5)", "██▎ ")]
    [Arguments("bar(5.0, 0::BIGNUM, 10, 4)", "██  ")]
    [Arguments("bar(5::BIGNUM, 0.0, 10, 4)", "██  ")]
    [Arguments("bar(5::BIGNUM, 0, 10.0, 4)", "██  ")]
    [Arguments("bar(5, 0::UHUGEINT, 10, 4)", "██  ")]
    [Arguments("bar(5, 0, 10::UHUGEINT, 4)", "██  ")]
    [Arguments("bar(5, 0, 10, 4::UHUGEINT)", "██  ")]
    [Arguments("bar('340282366920938463463374607431768211455'::UHUGEINT, 0, 10, 4)", "████")]
    [Arguments("bar(5::BIGNUM, 0, 10, 4)", "██  ")]
    [Arguments("bar(5, 0::BIGNUM, 10, 4)", "██  ")]
    [Arguments("bar(5, 0, 10::BIGNUM, 4)", "██  ")]
    [Arguments("bar(5, 0, 10, 4::BIGNUM)", "██  ")]
    public async Task RenderWideOperands(string expression, string expected)
    {
        var row = await new Database().Current.QuerySql($"SELECT {expression} AS result", CancellationToken.None).SingleAsync();
        await Assert.That(row[Result]).IsEqualTo(expected);
    }

    /// <summary>Scales values beyond the range of double.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task RenderHugeValues()
    {
        var huge = new string('9', HugeDigits);
        var query = $"SELECT bar('{huge}'::BIGNUM, 0, 10, 4) AS high, bar('-{huge}'::BIGNUM, 0, 10, 4) AS low, bar(5, 0, '{huge}'::BIGNUM, 4) AS maximum";
        var row = await new Database().Current.QuerySql(query, CancellationToken.None).SingleAsync();
        await Assert.That(row["high"]).IsEqualTo("████");
        await Assert.That(row["low"]).IsEqualTo("    ");
        await Assert.That(row["maximum"]).IsEqualTo("    ");
    }

    /// <summary>Rejects oversized widths and computes the last partial block exactly.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task RejectInvalidHugeOperands()
    {
        var huge = new string('9', HugeDigits);
        var width = $"SELECT bar(1, 0, 10, '{huge}'::BIGNUM)";
        var minimum = $"SELECT bar(1, '-{huge}'::BIGNUM, 10, 4) AS result";
        await Assert.That(async () => await new Database().Current.QuerySql(width, CancellationToken.None).SingleAsync()).Throws<ArgumentOutOfRangeException>();
        var row = await new Database().Current.QuerySql(minimum, CancellationToken.None).SingleAsync();
        await Assert.That(row[Result]).IsEqualTo("███▉");
    }
}
