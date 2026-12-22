// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB;

namespace Smoke;

/// <summary>Checks collation and ordering policies across SQL joins.</summary>
internal static class JoinPolicyChecks
{
    /// <summary>Verifies derived collation partitions and nearest numeric timestamps.</summary>
    /// <returns>The asynchronous verification operation.</returns>
    /// <exception cref="InvalidOperationException">A join produces an unexpected result.</exception>
    internal static async Task VerifyAsync()
    {
        const string asof = "SELECT b.tick AS matched FROM (SELECT 'A' COLLATE nocase AS symbol, 6 AS tick) a"
            + " ASOF JOIN (VALUES ('a', 1), ('a', 5), ('B', 6)) b(symbol,tick)"
            + " ON a.symbol = b.symbol AND a.tick >= b.tick";
        const string equality = "SELECT b.value AS matched FROM (SELECT 'A' COLLATE nocase AS symbol) a"
            + " JOIN (VALUES ('a', 7), ('B', 8)) b(symbol,value) ON a.symbol = b.symbol";
        const int nearestTick = 5;
        const int expectedValue = 7;
        var database = new Database();
        var nearest = await database.Current.QuerySql(asof, CancellationToken.None).SingleAsync().ConfigureAwait(false);
        var matched = await database.Current.QuerySql(equality, CancellationToken.None).SingleAsync().ConfigureAwait(false);
        if (nearest["matched"] is not nearestTick || matched["matched"] is not expectedValue)
        {
            throw new InvalidOperationException("SQL join collation or nearest timestamp produced an unexpected result.");
        }
    }
}
