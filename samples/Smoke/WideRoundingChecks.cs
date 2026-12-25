// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB;

namespace Smoke;

/// <summary>Checks wide integer projections in a native executable.</summary>
internal static class WideRoundingChecks
{
    /// <summary>Verifies exact results and a typed null without runtime code generation.</summary>
    /// <returns>Completion of the query.</returns>
    /// <exception cref="InvalidOperationException">A result lost precision or type information.</exception>
    internal static async Task VerifyAsync()
    {
        const long odd = 9_007_199_254_740_993L;
        const string sql = "SELECT ceil(v) AS c, floor(v) AS f, even(v) AS e, typeof(round(NULL::UBIGINT)) AS t FROM (SELECT '9007199254740993'::BIGINT AS v) AS data";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync().ConfigureAwait(false);
        if (!Equals(row["c"], odd) || !Equals(row["f"], odd) || !Equals(row["e"], odd + 1) || !Equals(row["t"], "HUGEINT"))
        {
            throw new InvalidOperationException("Wide integer rounding failed.");
        }
    }
}
