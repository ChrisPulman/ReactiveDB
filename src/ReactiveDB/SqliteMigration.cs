// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Transfers SQLite snapshot records into typed tables without reflection or SQL serialization.</summary>
/// <remarks>Converters must return immutable independent rows and preserve the intended key. Use SqliteRow.RowId
/// for INTEGER PRIMARY KEY aliases. Atomic failures publish nothing. Nonatomic failures retain earlier batches;
/// the last pending batch is withheld on a row-count mismatch. The snapshot remains caller-owned.</remarks>
public static class SqliteMigration
{
    /// <summary>Migrates a source table into an in-memory catalog.</summary>
    /// <typeparam name="TKey">Destination key type.</typeparam>
    /// <typeparam name="TRow">Immutable destination row type.</typeparam>
    /// <param name="destination">Destination catalog.</param>
    /// <param name="source">Caller-owned standalone snapshot.</param>
    /// <param name="sourceTable">Source table name.</param>
    /// <param name="definition">Destination typed schema.</param>
    /// <param name="convert">Explicit physical-to-typed mapping; throws on unsupported values.</param>
    /// <param name="options">Transfer and validation settings.</param>
    /// <param name="cancellationToken">Cancellation before publication.</param>
    /// <returns>Counts and the acknowledged destination version.</returns>
    public static ValueTask<SqliteMigrationResult> ImportAsync<TKey, TRow>(
        Database destination,
        SqliteSnapshot source,
        string sourceTable,
        TableDefinition<TKey, TRow> definition,
        Func<SqliteRow, TRow> convert,
        SqliteMigrationOptions options,
        CancellationToken cancellationToken)
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(destination);
        return ImportCoreAsync(destination.WriteAsync, source, sourceTable, definition, convert, options, cancellationToken);
    }

    /// <summary>Migrates a source table into a durable catalog using its normal journal and publication barriers.</summary>
    /// <typeparam name="TKey">Destination key type.</typeparam>
    /// <typeparam name="TRow">Immutable destination row type.</typeparam>
    /// <param name="destination">Destination file with the typed schema registered.</param>
    /// <param name="source">Caller-owned standalone snapshot.</param>
    /// <param name="sourceTable">Source table name.</param>
    /// <param name="definition">Destination typed schema.</param>
    /// <param name="convert">Explicit physical-to-typed mapping; throws on unsupported values.</param>
    /// <param name="options">Transfer and validation settings.</param>
    /// <param name="cancellationToken">Cancellation before publication.</param>
    /// <returns>Counts and the acknowledged destination version.</returns>
    public static ValueTask<SqliteMigrationResult> ImportAsync<TKey, TRow>(
        DatabaseFile destination,
        SqliteSnapshot source,
        string sourceTable,
        TableDefinition<TKey, TRow> definition,
        Func<SqliteRow, TRow> convert,
        SqliteMigrationOptions options,
        CancellationToken cancellationToken)
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(destination);
        return ImportCoreAsync(destination.WriteAsync, source, sourceTable, definition, convert, options, cancellationToken);
    }

    /// <summary>Migrates a source table into an in-memory catalog.</summary>
    /// <typeparam name="TKey">Destination key type.</typeparam>
    /// <typeparam name="TRow">Immutable destination row type.</typeparam>
    /// <param name="destination">Destination catalog.</param>
    /// <param name="source">Caller-owned standalone snapshot.</param>
    /// <param name="sourceTable">Source table name.</param>
    /// <param name="definition">Destination typed schema.</param>
    /// <param name="convert">Maps physical key-first records to immutable typed rows; throws on unsupported values.</param>
    /// <param name="options">Transfer and validation settings.</param>
    /// <param name="cancellationToken">Cancellation before publication.</param>
    /// <returns>Counts and the acknowledged destination version.</returns>
    public static ValueTask<SqliteMigrationResult> ImportWithoutRowIdAsync<TKey, TRow>(
        Database destination,
        SqliteSnapshot source,
        string sourceTable,
        TableDefinition<TKey, TRow> definition,
        Func<IReadOnlyList<object?>, TRow> convert,
        SqliteMigrationOptions options,
        CancellationToken cancellationToken)
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentNullException.ThrowIfNull(source);
        var transfer = new SqliteMigrationTransfer<IReadOnlyList<object?>, TKey, TRow>(
            destination.WriteAsync,
            source.ReadWithoutRowIdAsync,
            static row => row.Count,
            sourceTable,
            definition,
            convert,
            options);
        return transfer.RunAsync(cancellationToken);
    }

    /// <summary>Migrates a source table into a durable catalog using its normal journal and publication barriers.</summary>
    /// <typeparam name="TKey">Destination key type.</typeparam>
    /// <typeparam name="TRow">Immutable destination row type.</typeparam>
    /// <param name="destination">Destination file with the typed schema registered.</param>
    /// <param name="source">Caller-owned standalone snapshot.</param>
    /// <param name="sourceTable">Source table name.</param>
    /// <param name="definition">Destination typed schema.</param>
    /// <param name="convert">Maps physical key-first records to immutable typed rows; throws on unsupported values.</param>
    /// <param name="options">Transfer and validation settings.</param>
    /// <param name="cancellationToken">Cancellation before publication.</param>
    /// <returns>Counts and the acknowledged destination version.</returns>
    public static ValueTask<SqliteMigrationResult> ImportWithoutRowIdAsync<TKey, TRow>(
        DatabaseFile destination,
        SqliteSnapshot source,
        string sourceTable,
        TableDefinition<TKey, TRow> definition,
        Func<IReadOnlyList<object?>, TRow> convert,
        SqliteMigrationOptions options,
        CancellationToken cancellationToken)
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentNullException.ThrowIfNull(source);
        var transfer = new SqliteMigrationTransfer<IReadOnlyList<object?>, TKey, TRow>(
            destination.WriteAsync,
            source.ReadWithoutRowIdAsync,
            static row => row.Count,
            sourceTable,
            definition,
            convert,
            options);
        return transfer.RunAsync(cancellationToken);
    }

    /// <summary>Runs the same typed transfer with either destination's commit implementation.</summary>
    /// <typeparam name="TKey">Key type.</typeparam>
    /// <typeparam name="TRow">Row type.</typeparam>
    /// <param name="write">Destination transaction runner.</param>
    /// <param name="source">Snapshot.</param>
    /// <param name="sourceTable">Source table.</param>
    /// <param name="definition">Destination schema.</param>
    /// <param name="convert">Typed converter.</param>
    /// <param name="options">Settings.</param>
    /// <param name="token">Cancellation.</param>
    /// <returns>Successful transfer result.</returns>
    private static ValueTask<SqliteMigrationResult> ImportCoreAsync<TKey, TRow>(
        Func<Func<DatabaseTransaction, CancellationToken, ValueTask>, CancellationToken, ValueTask<long>> write,
        SqliteSnapshot source,
        string sourceTable,
        TableDefinition<TKey, TRow> definition,
        Func<SqliteRow, TRow> convert,
        SqliteMigrationOptions options,
        CancellationToken token)
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(source);
        var transfer = new SqliteMigrationTransfer<SqliteRow, TKey, TRow>(
            write,
            source.ReadTableAsync,
            static row => row.Values.Count,
            sourceTable,
            definition,
            convert,
            options);
        return transfer.RunAsync(token);
    }
}
