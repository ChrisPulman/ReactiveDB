// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks invalid argument ordering in value window functions.</summary>
public sealed class SqlSecondaryErrorTests
{
    /// <summary>Rejects incorrect argument counts and missing secondary ordering terms.</summary>
    /// <param name="expression">The malformed window expression.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("FIRST_VALUE(ORDER BY k)")]
    [Arguments("FIRST_VALUE(v, k ORDER BY k)")]
    [Arguments("LAST_VALUE(ORDER BY k)")]
    [Arguments("LAST_VALUE(v, k ORDER BY k)")]
    [Arguments("NTH_VALUE(v ORDER BY k)")]
    [Arguments("NTH_VALUE(v, 1, k ORDER BY k)")]
    [Arguments("FIRST_VALUE(v ORDER BY)")]
    [Arguments("LAST_VALUE(v ORDER BY)")]
    [Arguments("NTH_VALUE(v, 1 ORDER BY)")]
    public async Task RejectsMalformedArguments(string expression)
    {
        var sql = $"SELECT {expression} OVER (ORDER BY k) FROM (VALUES (1, 10)) t(k, v)";
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }

    /// <summary>Rejects a zero literal for the one-based NTH_VALUE position.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task RejectsZeroLiteral()
    {
        const string sql = "SELECT NTH_VALUE(v, 0 ORDER BY k) OVER (ORDER BY k) FROM (VALUES (1, 10)) t(k, v)";
        await Assert.That(static async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }

    /// <summary>Validates the current row's dynamic position even when its frame is empty.</summary>
    /// <param name="position">An invalid SQL position value.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("0")]
    [Arguments("-1")]
    [Arguments("NULL")]
    [Arguments("1.5")]
    public async Task RejectsInvalidDynamicPositionInEmptyFrame(string position)
    {
        var sql = $"SELECT NTH_VALUE(v, n ORDER BY k) OVER (ORDER BY k ROWS BETWEEN 1 PRECEDING AND 1 PRECEDING) FROM (VALUES (1, 10, {position})) t(k, v, n)";
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }
}
