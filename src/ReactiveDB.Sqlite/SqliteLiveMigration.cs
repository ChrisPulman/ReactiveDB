// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Imports live SQLite rows into explicitly mapped typed ReactiveDB tables.</summary>
/// <remarks>The source remains caller-owned. Atomic publication is the default. Converters must return
/// independent immutable rows and explicitly handle SQLite nulls and value types. Nonatomic failures can
/// retain previously committed batches. A source read must not depend on the destination writer.</remarks>
public static class SqliteLiveMigration
{
    /// <summary>Imports a live SQLite table into an in-memory typed catalog.</summary>
    /// <typeparam name="TKey">Destination key type.</typeparam>
    /// <typeparam name="TRow">Destination immutable row type.</typeparam>
    /// <param name="destination">Destination catalog.</param>
    /// <param name="source">Caller-owned live SQLite handle.</param>
    /// <param name="sourceTable">Literal source table name.</param>
    /// <param name="definition">Destination typed definition.</param>
    /// <param name="convert">Explicit mapping from named SQLite values to a typed row.</param>
    /// <param name="options">Batching and validation settings; null selects atomic defaults.</param>
    /// <param name="cancellationToken">Cancellation before publication.</param>
    /// <param name="schema">Attached SQLite schema name.</param>
    /// <returns>Transferred row and batch counts and acknowledged destination version.</returns>
    public static ValueTask<SqliteMigrationResult> ImportAsync<TKey, TRow>(
        Database destination,
        RelationalDatabase source,
        string sourceTable,
        TableDefinition<TKey, TRow> definition,
        Func<IReadOnlyDictionary<string, object?>, TRow> convert,
        SqliteMigrationOptions? options = null,
        CancellationToken cancellationToken = default,
        string schema = "main")
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(destination);
        return ImportCoreAsync(destination.WriteAsync, source, sourceTable, definition, convert, options, cancellationToken, schema);
    }

    /// <summary>Imports a live SQLite table through a durable catalog's normal publication barriers.</summary>
    /// <typeparam name="TKey">Destination key type.</typeparam>
    /// <typeparam name="TRow">Destination immutable row type.</typeparam>
    /// <param name="destination">Destination file with its typed schema registered.</param>
    /// <param name="source">Caller-owned live SQLite handle.</param>
    /// <param name="sourceTable">Literal source table name.</param>
    /// <param name="definition">Destination typed definition.</param>
    /// <param name="convert">Explicit mapping from named SQLite values to a typed row.</param>
    /// <param name="options">Batching and validation settings; null selects atomic defaults.</param>
    /// <param name="cancellationToken">Cancellation before publication.</param>
    /// <param name="schema">Attached SQLite schema name.</param>
    /// <returns>Transferred row and batch counts and acknowledged destination version.</returns>
    public static ValueTask<SqliteMigrationResult> ImportAsync<TKey, TRow>(
        DatabaseFile destination,
        RelationalDatabase source,
        string sourceTable,
        TableDefinition<TKey, TRow> definition,
        Func<IReadOnlyDictionary<string, object?>, TRow> convert,
        SqliteMigrationOptions? options = null,
        CancellationToken cancellationToken = default,
        string schema = "main")
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(destination);
        return ImportCoreAsync(destination.WriteAsync, source, sourceTable, definition, convert, options, cancellationToken, schema);
    }

    /// <summary>Creates one bounded transfer with the selected destination commit implementation.</summary>
    /// <typeparam name="TKey">Destination key type.</typeparam>
    /// <typeparam name="TRow">Destination row type.</typeparam>
    /// <param name="write">Destination transaction runner.</param>
    /// <param name="source">Live SQLite handle.</param>
    /// <param name="sourceTable">Literal source table name.</param>
    /// <param name="definition">Destination definition.</param>
    /// <param name="convert">Explicit typed converter.</param>
    /// <param name="options">Optional transfer settings.</param>
    /// <param name="token">Cancellation.</param>
    /// <param name="schema">SQLite schema.</param>
    /// <returns>Successful transfer result.</returns>
    private static ValueTask<SqliteMigrationResult> ImportCoreAsync<TKey, TRow>(
        Func<Func<DatabaseTransaction, CancellationToken, ValueTask>, CancellationToken, ValueTask<long>> write,
        RelationalDatabase source,
        string sourceTable,
        TableDefinition<TKey, TRow> definition,
        Func<IReadOnlyDictionary<string, object?>, TRow> convert,
        SqliteMigrationOptions? options,
        CancellationToken token,
        string schema)
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceTable);
        ArgumentException.ThrowIfNullOrWhiteSpace(schema);
        var transfer = new Transfer<TKey, TRow>(
            write,
            SqliteLive.ReadTableAsync(source, sourceTable, schema, token),
            definition,
            convert,
            options ?? new SqliteMigrationOptions());
        return transfer.RunAsync(token);
    }
    /// <summary>Owns one sequential migration's bounded conversion buffer and counters.</summary>
    /// <typeparam name="TKey">Key type.</typeparam>
    /// <typeparam name="TRow">Immutable row type.</typeparam>
    [System.Diagnostics.DebuggerDisplay("Rows = {_rows}, Batches = {_batches}")]
    private sealed class Transfer<TKey, TRow>
        where TKey : notnull
    {
        /// <summary>Runs a destination transaction through its normal publication path.</summary>
        private readonly Func<Func<DatabaseTransaction, CancellationToken, ValueTask>, CancellationToken, ValueTask<long>> _write;

        /// <summary>Caller-owned live row stream.</summary>
        private readonly IAsyncEnumerable<IReadOnlyDictionary<string, object?>> _source;

        /// <summary>Typed destination identity and key selector.</summary>
        private readonly TableDefinition<TKey, TRow> _definition;

        /// <summary>Explicit immutable row converter.</summary>
        private readonly Func<IReadOnlyDictionary<string, object?>, TRow> _convert;

        /// <summary>Validated transfer settings.</summary>
        private readonly SqliteMigrationOptions _options;

        /// <summary>Rows awaiting the next bulk insert.</summary>
        private readonly List<TRow> _buffer = [];

        /// <summary>Number of converted source records.</summary>
        private long _rows;

        /// <summary>Number of successful bulk inserts.</summary>
        private long _batches;

        /// <summary>Last acknowledged catalog version.</summary>
        private long _version;

        /// <summary>Whether the first nonatomic batch still needs to create its table.</summary>
        private bool _first = true;

        /// <summary>Initializes a new instance of the <see cref="Transfer{TKey, TRow}"/> class.</summary>
        /// <param name="write">Commit implementation.</param>
        /// <param name="source">Source live row stream.</param>
        /// <param name="definition">Target schema.</param>
        /// <param name="convert">Explicit converter.</param>
        /// <param name="options">Validation and batching settings.</param>
        internal Transfer(
            Func<Func<DatabaseTransaction, CancellationToken, ValueTask>, CancellationToken, ValueTask<long>> write,
            IAsyncEnumerable<IReadOnlyDictionary<string, object?>> source,
            TableDefinition<TKey, TRow> definition,
            Func<IReadOnlyDictionary<string, object?>, TRow> convert,
            SqliteMigrationOptions options)
        {
            ArgumentNullException.ThrowIfNull(source);
            ArgumentNullException.ThrowIfNull(definition);
            ArgumentNullException.ThrowIfNull(convert);
            ArgumentNullException.ThrowIfNull(options);
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.BatchRows);
            if (options.ExpectedRows is { } expected)
            {
                ArgumentOutOfRangeException.ThrowIfNegative(expected);
            }

            if (options.ExpectedColumns is { } columns)
            {
                ArgumentOutOfRangeException.ThrowIfNegativeOrZero(columns);
            }

            _write = write;
            _source = source;
            _definition = definition;
            _convert = convert;
            _options = options;
        }

        /// <summary>Publishes the transfer using the selected transaction boundary.</summary>
        /// <param name="token">Cancellation.</param>
        /// <returns>Acknowledged result.</returns>
        internal async ValueTask<SqliteMigrationResult> RunAsync(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (_options.Atomic)
            {
                _version = await _write(StageAsync, token).ConfigureAwait(false);
            }
            else
            {
                await ConsumeAsync(CommitBatchAsync, token).ConfigureAwait(false);
                if (_first)
                {
                    _version = await _write(
                        (transaction, cancellation) =>
                        {
                            cancellation.ThrowIfCancellationRequested();
                            _ = _options.Append ? transaction.Open(_definition) : transaction.Create(_definition);
                            return ValueTask.CompletedTask;
                        },
                        token).ConfigureAwait(false);
                }
            }

            return new(_rows, _batches, _version, _options.Atomic);
        }

        /// <summary>Stages all buffered inserts in one transaction.</summary>
        /// <param name="transaction">Private destination staging.</param>
        /// <param name="token">Cancellation.</param>
        /// <returns>Completion.</returns>
        private async ValueTask StageAsync(DatabaseTransaction transaction, CancellationToken token)
        {
            var table = _options.Append ? transaction.Open(_definition) : transaction.Create(_definition);
            await ConsumeAsync(
                async cancellation =>
                {
                    _ = await table.InsertAsync(_buffer, cancellation).ConfigureAwait(false);
                },
                token).ConfigureAwait(false);
        }

        /// <summary>Commits one buffer separately.</summary>
        /// <param name="token">Cancellation.</param>
        /// <returns>Completion.</returns>
        private async ValueTask CommitBatchAsync(CancellationToken token)
        {
            _version = await _write(
                async (transaction, cancellation) =>
                {
                    var table = _first && !_options.Append ? transaction.Create(_definition) : transaction.Open(_definition);
                    _ = await table.InsertAsync(_buffer, cancellation).ConfigureAwait(false);
                },
                token).ConfigureAwait(false);
            _first = false;
        }

        /// <summary>Converts bounded batches and reconciles the final source count before the final flush.</summary>
        /// <param name="flush">Atomic or per-batch insertion.</param>
        /// <param name="token">Cancellation.</param>
        /// <returns>Completion.</returns>
        /// <exception cref="FormatException">A physical record has an unexpected column count.</exception>
        /// <exception cref="InvalidDataException">The final source count differs from the expected count.</exception>
        private async ValueTask ConsumeAsync(Func<CancellationToken, ValueTask> flush, CancellationToken token)
        {
            var cursor = _source.GetAsyncEnumerator(token);
            try
            {
                while (await cursor.MoveNextAsync().ConfigureAwait(false))
                {
                    var row = cursor.Current;
                    token.ThrowIfCancellationRequested();
                    if (_options.ExpectedColumns is { } width && row.Count != width)
                    {
                        throw new FormatException($"Expected {width} physical columns; found {row.Count}.");
                    }

                    if (_buffer.Count == _options.BatchRows)
                    {
                        await flush(token).ConfigureAwait(false);
                        _batches++;
                        _buffer.Clear();
                    }

                    var value = _convert(row);
                    ArgumentNullException.ThrowIfNull(value);
                    _buffer.Add(value);
                    _rows++;
                }
            }
            finally
            {
                await cursor.DisposeAsync().ConfigureAwait(false);
            }

            token.ThrowIfCancellationRequested();
            if (_options.ExpectedRows is { } count && _rows != count)
            {
                throw new InvalidDataException($"Expected {count} source rows; read {_rows}.");
            }

            if (_buffer.Count == 0)
            {
                return;
            }

            await flush(token).ConfigureAwait(false);
            _batches++;
            _buffer.Clear();
        }
    }
}
