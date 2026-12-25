// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Schema;

/// <summary>
/// Reads files from start to end. A page further down continues the same pass, because every OFFSET would read the file again,
/// and the latest rows stay in memory so that short steps back need no new pass.
/// </summary>
/// <param name="run">Runs a query over the files.</param>
/// <param name="dialect">Writes the statements.</param>
internal sealed class FileRelationReader(Func<string, CancellationToken, ValueTask<ExecutionResult>> run, ISqlDialect dialect) : IRelationReader
{
    /// <summary>Largest number of values kept behind the current position.</summary>
    private const int KeptValues = 200_000;

    /// <summary>Largest number of rows kept behind the current position.</summary>
    private const int KeptRows = 20_000;

    /// <summary>Rows kept for relations with very many columns, which covers several pages.</summary>
    private const int MinimumRows = 1000;

    /// <summary>Rows read at once in a requested order, because each ordered read examines the whole file.</summary>
    private const int BlockRows = 2000;

    /// <summary>Number of directions in which an ordered block extends beyond the requested page.</summary>
    private const int Sides = 2;

    /// <summary>Lets one page advance the pass at a time.</summary>
    private readonly SemaphoreSlim _turn = new(1, 1);

    /// <summary>Stops every pass when the reader closes.</summary>
    private readonly CancellationTokenSource _closing = new();

    /// <summary>Current pass, or null before the first read.</summary>
    private FilePass? _pass;

    /// <summary>Whether the reader is closed.</summary>
    private int _closed;

    /// <inheritdoc/>
    public async ValueTask<object?[][]> ReadAsync(TableQuery query, long offset, int count, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _closed) != 0, this);
        if (_pass is { } old && !old.CanReach(query, offset, count))
        {
            // A pass that cannot return the page would otherwise finish its current step first, which can take a whole file.
            await old.StopAsync().ConfigureAwait(false);
        }

        await _turn.WaitAsync(cancellationToken).ConfigureAwait(false);
        var reading = Task.Run(() => AdvanceAsync(query, offset, count, cancellationToken), CancellationToken.None);

        // The caller leaves at once. The pass finishes its step in the background and keeps the rows it found.
        return await reading.WaitAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async ValueTask<long> CountAsync(TableQuery query, CancellationToken cancellationToken)
    {
        if (_pass is { Total: { } total } pass && pass.Reads(query))
        {
            return total;
        }

        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _closing.Token);
        var result = await run(dialect.Count(query), stop.Token).ConfigureAwait(false);
        return result.Rows is { } rows ? await CountQuery.ReadAsync(rows.Rows).ConfigureAwait(false) : 0;
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _closed, 1) != 0)
        {
            return;
        }

        await _closing.CancelAsync().ConfigureAwait(false);
        await _turn.WaitAsync(CancellationToken.None).ConfigureAwait(false);
        if (_pass is not null)
        {
            await _pass.DisposeAsync().ConfigureAwait(false);
        }

        _turn.Dispose();
        _closing.Dispose();
    }

    /// <summary>Selects the number of rows kept for a relation.</summary>
    /// <param name="columns">Number of columns.</param>
    /// <returns>Rows within the memory limit.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static int Kept(int columns) => Math.Clamp(KeptValues / Math.Max(columns, 1), MinimumRows, KeptRows);

    /// <summary>Reads a page and lets the next one start.</summary>
    /// <param name="query">Rows to read.</param>
    /// <param name="offset">Rows to skip.</param>
    /// <param name="count">Largest number of rows.</param>
    /// <param name="cancellationToken">Stops between two rows and keeps the pass.</param>
    /// <returns>The rows in model order.</returns>
    private async Task<object?[][]> AdvanceAsync(TableQuery query, long offset, int count, CancellationToken cancellationToken)
    {
        try
        {
            ObjectDisposedException.ThrowIf(Volatile.Read(ref _closed) != 0, this);
            cancellationToken.ThrowIfCancellationRequested();
            if (_pass is not { } pass || !pass.CanReach(query, offset, count))
            {
                pass = await ReplaceAsync(query, offset, count).ConfigureAwait(false);
            }

            try
            {
                return await pass.ReadAsync(offset, count, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                // A failed stream cannot continue, so a retry starts again.
                _pass = null;
                await pass.DisposeAsync().ConfigureAwait(false);
                throw;
            }
        }
        finally
        {
            _ = _turn.Release();
        }
    }

    /// <summary>Starts a pass that returns the page.</summary>
    /// <param name="query">Rows to read.</param>
    /// <param name="offset">Rows to skip.</param>
    /// <param name="count">Largest number of rows.</param>
    /// <returns>The new pass.</returns>
    private async ValueTask<FilePass> ReplaceAsync(TableQuery query, long offset, int count)
    {
        if (_pass is { } old)
        {
            _pass = null;
            await old.DisposeAsync().ConfigureAwait(false);
        }

        // An ordered pass over the whole file would keep every row in memory, so it returns one block.
        var isOrdered = query.Sort.Count != 0;
        var size = Math.Max(BlockRows, count);
        var start = isOrdered ? Math.Max(0, offset - ((size - count) / Sides)) : 0;
        var sql = dialect.Select(isOrdered ? RowOrder.Complete(query) : query, start, isOrdered ? size : 0);
        var limit = isOrdered ? start + size : long.MaxValue;
        _pass = new(query, start, limit, Math.Max(Kept(query.Table.Columns.Count), isOrdered ? size : count), token => run(sql, token), _closing.Token);
        return _pass;
    }
}
