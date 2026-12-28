// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB;

namespace Smoke;

/// <summary>Checks restricted SQL access through a read-only definer view.</summary>
internal static class RolesChecks
{
    /// <summary>Verifies the restricted role can read its granted view but not the source table.</summary>
    /// <returns>The asynchronous verification operation.</returns>
    /// <exception cref="InvalidOperationException">Authorization did not match the configured grants.</exception>
    internal static async Task VerifyAsync()
    {
        const int timeoutSeconds = 10;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(timeoutSeconds));
        var token = timeout.Token;
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE role_source (id INTEGER PRIMARY KEY)", token).ConfigureAwait(false);
        _ = await database.ExecuteSqlAsync("INSERT INTO role_source VALUES (1)", token).ConfigureAwait(false);
        _ = await database.ExecuteSqlAsync("CREATE ROLE role_reader", token).ConfigureAwait(false);
        _ = await database.ExecuteSqlAsync("CREATE VIEW role_projection SQL SECURITY DEFINER AS SELECT id FROM role_source", token).ConfigureAwait(false);
        _ = await database.ExecuteSqlAsync("GRANT CONNECT ON DATABASE reactivedb TO role_reader", token).ConfigureAwait(false);
        _ = await database.ExecuteSqlAsync("GRANT USAGE ON SCHEMA main TO role_reader", token).ConfigureAwait(false);
        _ = await database.ExecuteSqlAsync("GRANT SELECT ON VIEW role_projection TO role_reader", token).ConfigureAwait(false);

        var session = database.OpenSqlSession("role_reader");
        var projected = await session.QuerySql("SELECT id FROM role_projection", token).SingleAsync().ConfigureAwait(false);
        if (projected["id"] is not 1)
        {
            throw new InvalidOperationException("The restricted role did not read the granted view.");
        }

        try
        {
            _ = await session.QuerySql("SELECT id FROM role_source", token).SingleAsync().ConfigureAwait(false);
            throw new InvalidOperationException("The restricted role read an ungranted source table.");
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
