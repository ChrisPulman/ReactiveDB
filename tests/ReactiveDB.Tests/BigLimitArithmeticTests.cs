// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies the configured BIGNUM digit limit for SQL arithmetic.</summary>
public sealed class BigLimitArithmeticTests
{
    /// <summary>Preserves results within the limit, including zero, signs and mixed integer types.</summary>
    /// <param name="expression">SQL arithmetic expression.</param>
    /// <param name="expected">Expected invariant result.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("'999'::BIGNUM * '0'::BIGNUM", "0")]
    [Arguments("'0'::BIGNUM * '999'::BIGNUM", "0")]
    [Arguments("'31'::BIGNUM * '32'::BIGNUM", "992")]
    [Arguments("'-31'::BIGNUM * '32'::BIGNUM", "-992")]
    [Arguments("'-31'::BIGNUM * '-32'::BIGNUM", "992")]
    [Arguments("'998'::BIGNUM + '1'::BIGNUM", "999")]
    [Arguments("'-998'::BIGNUM - '1'::BIGNUM", "-999")]
    [Arguments("'999'::BIGNUM - '998'::BIGNUM", "1")]
    [Arguments("'-999'::BIGNUM // '2'::BIGNUM", "-499")]
    [Arguments("'-999'::BIGNUM % '2'::BIGNUM", "-1")]
    [Arguments("'499'::BIGNUM + 500", "999")]
    [Arguments("500 + '499'::BIGNUM", "999")]
    [Arguments("'333'::BIGNUM * 3", "999")]
    public async Task ArithmeticWithinLimit(string expression, string expected)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("SET bignum_max_digits = 3", CancellationToken.None);
        var row = await database.Current.QuerySql($"SELECT ({expression})::TEXT AS result", CancellationToken.None).SingleAsync();
        await Assert.That(row["result"]).IsEqualTo(expected);
    }

    /// <summary>Rejects arithmetic results that exceed the configured digit limit.</summary>
    /// <param name="expression">SQL arithmetic expression.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("'100'::BIGNUM * '100'::BIGNUM")]
    [Arguments("'32'::BIGNUM * '32'::BIGNUM")]
    [Arguments("'-32'::BIGNUM * '32'::BIGNUM")]
    [Arguments("'999'::BIGNUM + '1'::BIGNUM")]
    [Arguments("'-999'::BIGNUM - '1'::BIGNUM")]
    [Arguments("'999'::BIGNUM + 1")]
    [Arguments("1 + '999'::BIGNUM")]
    [Arguments("'500'::BIGNUM * 2")]
    public async Task ArithmeticExceedingLimitThrows(string expression)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("SET bignum_max_digits = 3", CancellationToken.None);
        await Assert.That(async () => await database.Current.QuerySql($"SELECT {expression} AS result", CancellationToken.None).SingleAsync()).Throws<OverflowException>();
    }
}
