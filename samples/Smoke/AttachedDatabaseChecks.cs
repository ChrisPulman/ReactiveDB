// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB;

namespace Smoke;

/// <summary>Checks attached in-memory catalogs in published applications.</summary>
internal static class AttachedDatabaseChecks
{
    /// <summary>Column returned by SHOW DATABASES.</summary>
    private const string DatabaseName = "database_name";

    /// <summary>Checks attachment, discovery, a cross-catalog join, and detachment.</summary>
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
        const string view = "CREATE VIEW scratch.sample_view AS SELECT id, CAST('bad' AS BIGINT) AS hazard FROM scratch.samples";
        _ = await connection.ExecuteSqlAsync(view, token).ConfigureAwait(false);
        var row = await connection.QuerySql(
            "SELECT s.id AS reading FROM readings r JOIN scratch.samples s ON r.id = s.id",
            token).SingleAsync(token).ConfigureAwait(false);
        var discovery = await VerifyDiscoveryAsync(connection, token).ConfigureAwait(false);
        var switched = await AttachedUseChecks.VerifyAsync(connection, token).ConfigureAwait(false);
        var detached = await connection.ExecuteSqlAsync("DETACH scratch", token).ConfigureAwait(false);
        var databases = await connection.QuerySql("SHOW DATABASES", token).ToArrayAsync(token).ConfigureAwait(false);
        const int expected = 7;
        return attached == 0 && detached == 0 && row["reading"] is expected && discovery && switched
            && connection.AttachedDatabases.Count == 0 && !Array.Exists(databases, static item => item[DatabaseName] is "scratch");
    }

    /// <summary>Checks database and scoped relation listings and an attached view description.</summary>
    /// <param name="connection">Connection with an attached catalog.</param>
    /// <param name="token">Cancellation token for discovery queries.</param>
    /// <returns>Whether the attached catalog and view metadata are visible.</returns>
    private static async Task<bool> VerifyDiscoveryAsync(DatabaseConnection connection, CancellationToken token)
    {
        var databases = await connection.QuerySql("SHOW DATABASES", token).ToArrayAsync(token).ConfigureAwait(false);
        var tables = await connection.QuerySql("SHOW TABLES FROM scratch.main", token).ToArrayAsync(token).ConfigureAwait(false);
        var fields = await connection.QuerySql("DESCRIBE scratch.main.sample_view", token).ToArrayAsync(token).ConfigureAwait(false);
        const int expectedRelations = 2;
        const int expectedFields = 2;
        return Array.Exists(databases, static row => row[DatabaseName] is "reactivedb")
            && Array.Exists(databases, static row => row[DatabaseName] is "scratch")
            && tables.Length == expectedRelations
            && Array.Exists(tables, static row => row["name"] is "samples")
            && Array.Exists(tables, static row => row["name"] is "sample_view")
            && fields.Length == expectedFields && fields[0]["column_name"] is "id" && fields[0]["column_type"] is "INTEGER"
            && fields[1]["column_name"] is "hazard" && fields[1]["column_type"] is "BIGINT";
    }
}
