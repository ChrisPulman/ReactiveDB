// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Transfers SQLite snapshot records into typed tables without reflection or SQL serialization.</summary>
public static partial class SqliteMigration
{
    /// <summary>Imports selected SQLite tables into an in-memory catalog atomically.</summary>
    /// <param name="destination">Destination catalog.</param>
    /// <param name="source">Caller-owned immutable SQLite snapshot.</param>
    /// <param name="tables">Source table names; an empty list selects all user tables.</param>
    /// <param name="batchRows">Maximum number of rows per insert batch within the atomic transaction.</param>
    /// <param name="cancellationToken">Cancellation during profiling, import and before publication.</param>
    /// <returns>Imported counts and the acknowledged atomic destination version.</returns>
    /// <exception cref="ArgumentNullException">The destination, source or table list is null.</exception>
    /// <remarks>The transfer profiles source values in a first pass and imports them in a second pass using
    /// the inferred column profiles. All selected tables publish in one transaction; existing destination
    /// tables are never overwritten. The immutable source snapshot remains caller-owned.</remarks>
    public static ValueTask<SqliteMigrationResult> ImportTablesAsync(
        Database destination,
        SqliteSnapshot source,
        IReadOnlyList<string> tables,
        int batchRows,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(destination);
        return SqliteCatalogTransfer.ImportAsync(destination.WriteAsync, source, tables, batchRows, cancellationToken);
    }

    /// <summary>Imports selected SQLite tables into a durable catalog atomically.</summary>
    /// <param name="destination">Destination database file.</param>
    /// <param name="source">Caller-owned immutable SQLite snapshot.</param>
    /// <param name="tables">Source table names; an empty list selects all user tables.</param>
    /// <param name="batchRows">Maximum number of rows per insert batch within the atomic transaction.</param>
    /// <param name="cancellationToken">Cancellation during profiling, import and before publication.</param>
    /// <returns>Imported counts and the acknowledged atomic destination version.</returns>
    /// <exception cref="ArgumentNullException">The destination, source or table list is null.</exception>
    /// <remarks>The transfer profiles source values in a first pass and imports them in a second pass using
    /// the inferred column profiles. All selected tables publish in one transaction through the destination's
    /// normal journal barriers. Existing tables are never overwritten; the source remains caller-owned.</remarks>
    public static ValueTask<SqliteMigrationResult> ImportTablesAsync(
        DatabaseFile destination,
        SqliteSnapshot source,
        IReadOnlyList<string> tables,
        int batchRows,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(destination);
        return SqliteCatalogTransfer.ImportAsync(destination.WriteAsync, source, tables, batchRows, cancellationToken);
    }
}
