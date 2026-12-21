// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB;

namespace Smoke;

/// <summary>Checks retrying an in-memory write after a conflicting commit.</summary>
internal static class WriteRetryChecks
{
    /// <summary>Forces one stale transaction and verifies the retried write is published.</summary>
    /// <returns>Whether the retry count, committed version, and final rows match.</returns>
    internal static async Task<bool> VerifyAsync()
    {
        const int maximumAttempts = 2;
        const int expectedRows = 2;
        const int secondAttempt = 2;
        var token = CancellationToken.None;
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE retry_smoke (id INTEGER)", token).ConfigureAwait(false);
        var attempts = new List<int>();
        var options = new DatabaseWriteRetryOptions(maximumAttempts, TimeSpan.Zero, TimeSpan.FromMinutes(1));
        var version = await database.WriteWithRetryAsync(
            async (transaction, attempt, cancellationToken) =>
            {
                attempts.Add(attempt.Number);
                _ = await transaction.ExecuteSqlAsync("INSERT INTO retry_smoke VALUES (1)", cancellationToken).ConfigureAwait(false);
                if (attempt.Number == 1)
                {
                    _ = await database.ExecuteSqlAsync("INSERT INTO retry_smoke VALUES (2)", cancellationToken).ConfigureAwait(false);
                }
            },
            options,
            token).ConfigureAwait(false);
        var rows = await database.Current.QuerySql("SELECT id FROM retry_smoke ORDER BY id", token).ToArrayAsync().ConfigureAwait(false);
        return attempts is [1, secondAttempt]
            && version == database.Current.Version
            && rows.Length == expectedRows && rows[0]["id"] is 1 && rows[1]["id"] is secondAttempt;
    }
}
