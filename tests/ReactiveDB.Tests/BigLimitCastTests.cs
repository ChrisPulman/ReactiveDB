// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Validates numeric and text casts against the same three-digit budget.</summary>
public sealed class BigLimitCastTests
{
    /// <summary>Checks sign, formatting and rounding before accepting a conversion.</summary>
    /// <param name="input">SQL operand.</param>
    /// <param name="expected">Expected decimal result or null.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("' -001 '", "-1")]
    [Arguments("'+999'", "999")]
    [Arguments("'0001'", null)]
    [Arguments("1000", null)]
    [Arguments("999", "999")]
    [Arguments("999.9::DOUBLE", null)]
    [Arguments("999.9::DECIMAL(4,1)", null)]
    [Arguments("1000::UHUGEINT", null)]
    [Arguments("NULL", null)]
    public async Task BudgetedCasts(string input, string? expected)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("SET bignum_max_digits = 3", CancellationToken.None);
        var row = await database.Current.QuerySql($"SELECT TRY_CAST({input} AS BIGNUM)::VARCHAR AS n", CancellationToken.None).SingleAsync();
        await Assert.That(row["n"]).IsEqualTo(expected);
    }
}
