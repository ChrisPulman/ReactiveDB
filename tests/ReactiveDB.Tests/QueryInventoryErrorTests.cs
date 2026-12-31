// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks end-to-end rejection evidence for query inventory boundaries.</summary>
public sealed class QueryInventoryErrorTests
{
    /// <summary>Malformed membership lists are rejected by SQL execution.</summary>
    /// <param name="predicate">Invalid predicate.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("i IN (1,)")]
    [Arguments("i IN (,1)")]
    [Arguments("i NOT IN")]
    public async Task MalformedMembershipIsRejected(string predicate)
    {
        var database = new Database();
        await database.ExecuteSqlAsync("CREATE TABLE source (i INTEGER)", CancellationToken.None);
        await database.ExecuteSqlAsync("INSERT INTO source VALUES (1)", CancellationToken.None);
        await Assert.That(async () => await database.Current.QuerySql($"SELECT i FROM source WHERE {predicate}", CancellationToken.None).ToArrayAsync())
            .Throws<FormatException>();
    }

    /// <summary>Empty typed input cannot hide invalid navigation or ranking declarations.</summary>
    /// <param name="call">Invalid window call.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("NTILE(2 IGNORE NULLS)")]
    [Arguments("LAG(i, 1, 2, 3 IGNORE NULLS)")]
    [Arguments("FIRST_VALUE(i, 1 IGNORE NULLS)")]
    [Arguments("NTH_VALUE(i IGNORE NULLS)")]
    public async Task InvalidWindowDeclarationFailsOnEmptyInput(string call)
    {
        var database = new Database();
        await database.ExecuteSqlAsync("CREATE TABLE source (i INTEGER)", CancellationToken.None);
        await Assert.That(async () => await database.ExecuteSqlAsync($"CREATE TABLE invalid_result AS SELECT {call} OVER () AS value FROM source", CancellationToken.None))
            .Throws<FormatException>();
    }
}
