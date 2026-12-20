// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB;

namespace Smoke;

/// <summary>Exercises packed BIT values through SQL in the packaged consumer.</summary>
internal static class BitStringChecks
{
    /// <summary>Checks SQL insertion, counting, and conversion of a non-byte-aligned BIT value.</summary>
    /// <returns>The verification task.</returns>
    /// <exception cref="InvalidOperationException">The SQL result does not preserve the BIT value.</exception>
    internal static async Task VerifyAsync()
    {
        const string expectedBits = "001011001";
        const long expectedCount = 4L;
        var database = new Database();
        _ = await database.WriteAsync(
            static async (transaction, token) =>
            {
                _ = await transaction.ExecuteSqlAsync("CREATE TABLE bit_smoke (value BIT)", token).ConfigureAwait(false);
                _ = await transaction.ExecuteSqlAsync("INSERT INTO bit_smoke VALUES (CAST('001011001' AS BIT))", token).ConfigureAwait(false);
            },
            CancellationToken.None).ConfigureAwait(false);

        const string sql = "SELECT value, BIT_COUNT(value) AS ones, CAST(value AS VARCHAR) AS digits FROM bit_smoke";
        var row = await database.Current.QuerySql(sql, CancellationToken.None).SingleAsync().ConfigureAwait(false);
        if (row["value"] is not BitString bits || bits.ToString() != expectedBits
            || row["ones"] is not expectedCount || row["digits"] is not expectedBits)
        {
            throw new InvalidOperationException("SQL BIT insertion, count, or round-trip returned an unexpected result.");
        }
    }
}
