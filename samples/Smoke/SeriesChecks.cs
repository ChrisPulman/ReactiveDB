// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB;

namespace Smoke;

/// <summary>Exercises generated SQL series in the packaged consumer.</summary>
internal static class SeriesChecks
{
    /// <summary>Checks inclusive filtering across batch boundaries.</summary>
    /// <param name="snapshot">Catalog used to query the series.</param>
    /// <returns>The verification task.</returns>
    /// <exception cref="InvalidOperationException">The query returned an unexpected count.</exception>
    internal static async Task VerifyBatchFilterAsync(DatabaseSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        const string sql = "SELECT COUNT(*) AS n FROM range(515) t(i) WHERE i BETWEEN 259 AND 514";
        const long expectedCount = 256L;
        var result = await snapshot.QuerySql(sql, CancellationToken.None).SingleAsync().ConfigureAwait(false);
        if (result["n"] is not expectedCount)
        {
            throw new InvalidOperationException($"Expected {expectedCount} filtered series rows, but got {result["n"]}.");
        }
    }
}
