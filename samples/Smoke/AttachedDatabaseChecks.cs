// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB;

namespace Smoke;

/// <summary>Checks attached in-memory catalogs in published applications.</summary>
internal static class AttachedDatabaseChecks
{
    /// <summary>Checks SQL attachment, insertion, a cross-catalog join, and detachment.</summary>
    /// <returns>Whether the attached catalog returns the expected joined row and detaches.</returns>
    internal static async Task<bool> VerifyAsync()
    {
        var token = CancellationToken.None;
        await using var connection = new DatabaseConnection(new Database());
        _ = await connection.ExecuteSqlAsync("CREATE TABLE readings (id INTEGER)", token).ConfigureAwait(false);
        _ = await connection.ExecuteSqlAsync("INSERT INTO readings VALUES (7)", token).ConfigureAwait(false);
        var attached = await connection.ExecuteSqlAsync("ATTACH ':memory:' AS scratch", token).ConfigureAwait(false);
        _ = await connection.ExecuteSqlAsync("CREATE TABLE scratch.samples (id INTEGER)", token).ConfigureAwait(false);
        _ = await connection.ExecuteSqlAsync("INSERT INTO scratch.samples VALUES (7)", token).ConfigureAwait(false);
        var row = await connection.QuerySql(
            "SELECT s.id AS reading FROM readings r JOIN scratch.samples s ON r.id = s.id",
            token).SingleAsync().ConfigureAwait(false);
        var detached = await connection.ExecuteSqlAsync("DETACH scratch", token).ConfigureAwait(false);
        const int expected = 7;
        return attached == 0 && detached == 0 && row["reading"] is expected && connection.AttachedDatabases.Count == 0;
    }
}
