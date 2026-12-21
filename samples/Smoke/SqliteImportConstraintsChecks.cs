// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB;
using ReactiveDB.Tests;

namespace Smoke;

/// <summary>Checks imported SQLite relational constraints in published applications.</summary>
internal static class SqliteImportConstraintsChecks
{
    /// <summary>Imports the fixture and verifies foreign keys and unique constraints.</summary>
    /// <param name="token">Cancellation token for migration and SQL operations.</param>
    /// <returns>Whether imported rows and constraints match the fixture.</returns>
    internal static async Task<bool> VerifyAsync(CancellationToken token)
    {
        const int batchRows = 2;
        const long expectedRows = 5;
        await using var stream = SqliteRelationalFixture.Open();
        await using var source = await SqliteSnapshot.OpenAsync(stream, true, token).ConfigureAwait(false);
        var database = new Database();
        var result = await SqliteMigration.ImportTablesAsync(database, source, [], batchRows, token).ConfigureAwait(false);
        if (!result.Atomic || result.Rows != expectedRows)
        {
            return false;
        }

        var parent = await database.Current.QuerySql("SELECT code FROM parents WHERE id = 1", token).SingleAsync(token).ConfigureAwait(false);
        var children = await database.Current.QuerySql("SELECT COUNT(*) AS n FROM children WHERE parent_id = 1", token).SingleAsync(token).ConfigureAwait(false);
        return parent["code"] is "alpha" && children["n"] is long count && count > 0
            && await RejectAsync(database, "DELETE FROM parents WHERE id = 1", token).ConfigureAwait(false)
            && await RejectAsync(database, "INSERT INTO parents VALUES (3, 'alpha', 'us', 99)", token).ConfigureAwait(false)
            && await RejectAsync(database, "INSERT INTO parents VALUES (3, 'gamma', 'eu', 10)", token).ConfigureAwait(false);
    }

    /// <summary>Checks that a constraint rejects a write without publishing a new version.</summary>
    /// <param name="database">Migration destination.</param>
    /// <param name="sql">Mutation violating an imported constraint.</param>
    /// <param name="token">Cancellation token for the write.</param>
    /// <returns>Whether the mutation was rejected without publication.</returns>
    private static async Task<bool> RejectAsync(Database database, string sql, CancellationToken token)
    {
        var before = database.Current;
        try
        {
            _ = await database.ExecuteSqlAsync(sql, token).ConfigureAwait(false);
            return false;
        }
        catch (InvalidOperationException)
        {
            return ReferenceEquals(before, database.Current);
        }
    }
}
