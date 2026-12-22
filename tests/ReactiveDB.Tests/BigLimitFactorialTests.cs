// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB.Tests;

/// <summary>Checks configured factorial result limits.</summary>
public sealed class BigLimitFactorialTests
{
    /// <summary>Six factorial.</summary>
    private const int SixFactorial = 720;

    /// <summary>Accepts factorials within the configured boundary.</summary>
    /// <param name="expression">Factorial expression.</param>
    /// <returns>The asynchronous test.</returns>
    [Test]
    [Arguments("factorial('6'::BIGNUM)")]
    [Arguments("('6'::UHUGEINT)!")]
    public async Task WithinLimit(string expression)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("SET bignum_max_digits=3", CancellationToken.None);
        var row = await database.Current.QuerySql($"SELECT {expression} AS result", CancellationToken.None).SingleAsync();
        await Assert.That(row["result"]).IsEqualTo(new BigInteger(SixFactorial));
    }

    /// <summary>Rejects factorials exceeding the configured boundary.</summary>
    /// <param name="expression">Factorial expression.</param>
    /// <returns>The asynchronous test.</returns>
    [Test]
    [Arguments("factorial('7'::BIGNUM)")]
    [Arguments("('7'::UHUGEINT)!")]
    [Arguments("factorial('999'::BIGNUM)")]
    public async Task ExceedsLimit(string expression)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("SET bignum_max_digits=3", CancellationToken.None);
        await Assert.That(async () => await database.Current.QuerySql($"SELECT {expression} AS result", CancellationToken.None).SingleAsync()).Throws<OverflowException>();
    }
}
