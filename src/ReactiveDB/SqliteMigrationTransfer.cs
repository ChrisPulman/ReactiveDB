// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Owns one sequential migration's bounded conversion buffer and counters.</summary>
/// <typeparam name="TSource">Physical record type.</typeparam>
/// <typeparam name="TKey">Key type.</typeparam>
/// <typeparam name="TRow">Immutable row type.</typeparam>
[System.Diagnostics.DebuggerDisplay("Rows = {_rows}, Batches = {_batches}")]
internal sealed class SqliteMigrationTransfer<TSource, TKey, TRow>
    where TKey : notnull
{
    /// <summary>Runs a destination transaction through its normal publication path.</summary>
    private readonly Func<Func<DatabaseTransaction, CancellationToken, ValueTask>, CancellationToken, ValueTask<long>> _write;

    /// <summary>Caller-owned standalone snapshot.</summary>
    private readonly Func<string, CancellationToken, IAsyncEnumerable<TSource>> _read;

    /// <summary>Counts physical record columns.</summary>
    private readonly Func<TSource, int> _columnCount;

    /// <summary>Physical source table name.</summary>
    private readonly string _sourceTable;

    /// <summary>Typed destination identity and key selector.</summary>
    private readonly TableDefinition<TKey, TRow> _definition;

    /// <summary>Explicit immutable row converter.</summary>
    private readonly Func<TSource, TRow> _convert;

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

    /// <summary>Initializes a new instance of the <see cref="SqliteMigrationTransfer{TSource, TKey, TRow}"/> class.</summary>
    /// <param name="write">Commit implementation.</param>
    /// <param name="read">Physical record reader.</param>
    /// <param name="columnCount">Physical column counter.</param>
    /// <param name="sourceTable">Table name.</param>
    /// <param name="definition">Target schema.</param>
    /// <param name="convert">Explicit converter.</param>
    /// <param name="options">Validation and batching settings.</param>
    internal SqliteMigrationTransfer(
        Func<Func<DatabaseTransaction, CancellationToken, ValueTask>, CancellationToken, ValueTask<long>> write,
        Func<string, CancellationToken, IAsyncEnumerable<TSource>> read,
        Func<TSource, int> columnCount,
        string sourceTable,
        TableDefinition<TKey, TRow> definition,
        Func<TSource, TRow> convert,
        SqliteMigrationOptions options)
    {
        ArgumentNullException.ThrowIfNull(read);
        ArgumentNullException.ThrowIfNull(columnCount);
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceTable);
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
        _read = read;
        _columnCount = columnCount;
        _sourceTable = sourceTable;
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
        var cursor = _read(_sourceTable, token).GetAsyncEnumerator(token);
        try
        {
            while (await cursor.MoveNextAsync().ConfigureAwait(false))
            {
                var row = cursor.Current;
                token.ThrowIfCancellationRequested();
                if (_options.ExpectedColumns is { } width && _columnCount(row) != width)
                {
                    throw new FormatException($"Expected {width} physical columns; found {_columnCount(row)}.");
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
