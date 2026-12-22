// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB.Tests;

/// <summary>Verifies BIGNUM function results respect the configured digit limit.</summary>
public sealed class BigLimitFunctionTests
{
    /// <summary>Accepts function results within the configured limit.</summary>
    /// <param name="expression">The SQL function expression.</param>
    /// <param name="expected">The expected integer result.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("even('997'::BIGNUM)", 998)]
    [Arguments("round('994'::BIGNUM, -1)", 990)]
    [Arguments("binom('14'::BIGNUM, 3)", 364)]
    [Arguments("lcm('37'::BIGNUM, 27)", 999)]
    public async Task FunctionResultWithinLimit(string expression, int expected)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("SET bignum_max_digits = 3", CancellationToken.None);
        var row = await database.Current.QuerySql($"SELECT {expression} AS result", CancellationToken.None).SingleAsync();
        await Assert.That(row["result"]).IsEqualTo(new BigInteger(expected));
    }

    /// <summary>Rejects function results that exceed the configured limit.</summary>
    /// <param name="expression">The SQL function expression.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("even('999'::BIGNUM)")]
    [Arguments("round('999'::BIGNUM, -1)")]
    [Arguments("binom('14'::BIGNUM, 4)")]
    [Arguments("lcm('37'::BIGNUM, 28)")]
    public async Task FunctionResultExceedsLimit(string expression)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("SET bignum_max_digits = 3", CancellationToken.None);
        await Assert.That(async () => await database.Current.QuerySql($"SELECT {expression} AS result", CancellationToken.None).SingleAsync())
            .Throws<OverflowException>();
    }
}
