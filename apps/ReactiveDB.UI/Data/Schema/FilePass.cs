// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Schema;

/// <summary>One forward read of a query, which remembers its latest rows. One caller advances it at a time.</summary>
internal sealed class FilePass : IAsyncDisposable
{
    /// <summary>Query that the rows belong to.</summary>
    private readonly TableQuery _query;

    /// <summary>First row that the pass can return.</summary>
    private readonly long _start;

    /// <summary>First row after those that the statement returns.</summary>
    private readonly long _limit;

    /// <summary>Starts the statement.</summary>
    private readonly Func<CancellationToken, ValueTask<ExecutionResult>> _run;

    /// <summary>Stops the statement.</summary>
    private readonly CancellationTokenSource _stop;

    /// <summary>Converts rows to the order of the table model.</summary>
    private readonly RowProjector _projector;

    /// <summary>Latest rows in a circle, where the position of a row is its number modulo the length.</summary>
    private readonly object?[]?[] _kept;

    /// <summary>Column names of the statement.</summary>
    private ColumnNames? _names;

    /// <summary>Open stream, or null before the first row and after the last one.</summary>
    private IAsyncEnumerator<object?[]>? _rows;

    /// <summary>Number of the next row that the stream returns.</summary>
    private long _position;

    /// <summary>Rows before the end of the relation, or minus one while the end is not known.</summary>
    private long _total = -1;

    /// <summary>Whether the statement ended.</summary>
    private bool _ended;

    /// <summary>Initializes a new instance of the <see cref="FilePass"/> class.</summary>
    /// <param name="query">Query that the rows belong to.</param>
    /// <param name="start">Number of the first returned row.</param>
    /// <param name="limit">Number after the last row that the statement can return.</param>
    /// <param name="kept">Number of rows to remember.</param>
    /// <param name="run">Starts the statement.</param>
    /// <param name="closing">Stops the statement with its reader.</param>
    internal FilePass(TableQuery query, long start, long limit, int kept, Func<CancellationToken, ValueTask<ExecutionResult>> run, CancellationToken closing)
    {
        _query = query;
        _start = start;
        _position = start;
        _limit = limit;
        _run = run;
        _stop = CancellationTokenSource.CreateLinkedTokenSource(closing);
        _projector = new(query.Table.Columns);
        _kept = new object?[]?[kept];
    }

    /// <summary>Gets the exact number of rows, or null while the end is not known.</summary>
    internal long? Total => Volatile.Read(ref _total) is >= 0 and var total ? total : null;

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        await StopAsync().ConfigureAwait(false);
        if (_rows is { } rows)
        {
            _rows = null;
            try
            {
                await rows.DisposeAsync().ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // Stopping the statement is the purpose of the call.
            }
        }

        _stop.Dispose();
    }

    /// <summary>Reports whether the pass belongs to a query.</summary>
    /// <param name="query">Rows to read.</param>
    /// <returns>Whether it returns the same rows in the same order.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal bool Reads(TableQuery query) => ReferenceEquals(query, _query);

    /// <summary>Reports whether the pass can return a page without starting again.</summary>
    /// <param name="query">Rows to read.</param>
    /// <param name="offset">Number of the first row.</param>
    /// <param name="count">Number of rows.</param>
    /// <returns>Whether every row is kept or still ahead.</returns>
    internal bool CanReach(TableQuery query, long offset, int count)
    {
        if (!Reads(query) || _stop.IsCancellationRequested || count > _kept.Length)
        {
            return false;
        }

        // Beyond the last returned row, only the end of the relation is known to have no rows.
        return offset >= Math.Max(_start, Volatile.Read(ref _position) - _kept.Length) && (offset + count <= _limit || Total is not null);
    }

    /// <summary>Asks the statement to stop.</summary>
    /// <returns>Completion of the request, not of the statement.</returns>
    internal async ValueTask StopAsync()
    {
        try
        {
            await _stop.CancelAsync().ConfigureAwait(false);
        }
        catch (ObjectDisposedException)
        {
            // The pass was replaced in the meantime.
        }
    }

    /// <summary>Reads a page, continuing the statement when needed.</summary>
    /// <param name="offset">Number of the first row.</param>
    /// <param name="count">Largest number of rows.</param>
    /// <param name="cancellationToken">Stops between two rows. The rows found so far stay available.</param>
    /// <returns>The rows in model order.</returns>
    internal async ValueTask<object?[][]> ReadAsync(long offset, int count, CancellationToken cancellationToken)
    {
        while (!_ended && _position < offset + count)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await StepAsync().ConfigureAwait(false);
        }

        var available = (int)Math.Clamp(_position - offset, 0, count);
        var page = new object?[available][];
        for (var index = 0; index < available; index++)
        {
            page[index] = _kept[(offset + index) % _kept.Length]!;
        }

        return page;
    }

    /// <summary>Reads the next row.</summary>
    /// <returns>Completion of the step.</returns>
    private async ValueTask StepAsync()
    {
        if (_rows is null)
        {
            var result = await _run(_stop.Token).ConfigureAwait(false);
            _names = result.Rows?.Columns;
            _rows = result.Rows?.Rows.GetAsyncEnumerator(_stop.Token);
        }

        if (_rows is not null && await _rows.MoveNextAsync().ConfigureAwait(false))
        {
            _kept[_position % _kept.Length] = _projector.FromPositional(_names!.Current, _rows.Current);
            Volatile.Write(ref _position, _position + 1);
            return;
        }

        _ended = true;
        if (_position < _limit && (_position > _start || _start == 0))
        {
            Volatile.Write(ref _total, _position);
        }
    }
}
