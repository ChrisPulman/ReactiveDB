// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Editing;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Results;

/// <summary>The pages of one query. Rows are requested without waiting, and the latest request is always served first.</summary>
internal sealed class PageSet : IAsyncDisposable
{
    /// <summary>Rows in one page.</summary>
    internal const int PageRows = 200;

    /// <summary>Pages kept in memory.</summary>
    internal const int MaximumPages = 32;

    /// <summary>Pages that always stay in memory, because the view can show them together.</summary>
    private const int VisiblePages = 3;

    /// <summary>Memory after which old pages leave early, in bytes.</summary>
    private const long MaximumBytes = 64L << 20;

    /// <summary>Pages read at the same time.</summary>
    private const int MaximumLoads = 2;

    /// <summary>Reads running at the same time, including those that are still stopping.</summary>
    private const int MaximumRunning = 4;

    /// <summary>Guards the state.</summary>
    private readonly Lock _gate = new();

    /// <summary>Reads the relation.</summary>
    private readonly IRelationReader _reader;

    /// <summary>Announces the first row of a page that arrived, or minus one when anything else changed.</summary>
    private readonly Action<PageSet, int> _changed;

    /// <summary>Runs whatever changes the rows on the thread that uses them.</summary>
    private readonly Func<Action, Task> _apply;

    /// <summary>Stops every read.</summary>
    private readonly CancellationTokenSource _closing = new();

    /// <summary>Completes when the first requested pages arrived or failed.</summary>
    private readonly TaskCompletionSource _ready = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Pages in memory.</summary>
    private readonly Dictionary<int, RowPage> _pages = [];

    /// <summary>Requested pages, newest first.</summary>
    private readonly List<int> _wanted = [];

    /// <summary>Reads that can still deliver a page.</summary>
    private readonly Dictionary<int, CancellationTokenSource> _loads = [];

    /// <summary>Two latest pages shown, newest first.</summary>
    private (int Latest, int Previous) _shown;

    /// <summary>Page that the view reaches next, or minus one.</summary>
    private int _ahead = -1;

    /// <summary>Counts uses of pages.</summary>
    private long _clock;

    /// <summary>Memory of all pages.</summary>
    private long _bytes;

    /// <summary>Reads that have not ended.</summary>
    private int _running;

    /// <summary>Rows known so far.</summary>
    private long _rows;

    /// <summary>Whether <see cref="_rows"/> is exact.</summary>
    private bool _isExact;

    /// <summary>Whether a full page at the end leaves <see cref="_rows"/> as it is.</summary>
    private bool _isHeld;

    /// <summary>Whether the count was started.</summary>
    private bool _isCounted;

    /// <summary>Whether no further page is loaded.</summary>
    private bool _isStopped;

    /// <summary>Why loading stopped.</summary>
    private Exception? _error;

    /// <summary>Users of the reader, including the set itself until it is disposed.</summary>
    private int _users = 1;

    /// <summary>Initializes a new instance of the <see cref="PageSet"/> class and starts loading.</summary>
    /// <param name="reader">Reader owned by the set.</param>
    /// <param name="query">Rows to read.</param>
    /// <param name="first">Pages to load first.</param>
    /// <param name="isDescribed">Whether the description of the table was just read, so that its exact number of rows still applies. Otherwise the rows are counted again.</param>
    /// <param name="changed">Receives the first row of a page that arrived, or minus one when anything else changed.</param>
    /// <param name="apply">Runs whatever changes the rows on the thread that uses them.</param>
    /// <param name="known">Number of the same rows a moment ago, which is better than the estimate of the source, or minus one.</param>
    internal PageSet(IRelationReader reader, TableQuery query, (int Latest, int Previous) first, bool isDescribed, Action<PageSet, int> changed, Func<Action, Task> apply, int known = -1)
    {
        _reader = reader;
        _changed = changed;
        _apply = apply;
        _shown = first;
        _wanted.Add(first.Latest);
        if (first.Previous != first.Latest)
        {
            _wanted.Add(first.Previous);
        }

        Query = query;
        Columns = new();

        // Readers return the row number of a table without a key as the last value, but it is not a column to show.
        Columns.Set(RowProjector.Names(query.Table.Columns)[..RowIdentity.VisibleColumns(query.Table)]);
        if (known >= 0)
        {
            _rows = known;
        }
        else if (query is { Filters.Count: 0, Find: null or "" })
        {
            _rows = Math.Max(query.Table.Rows ?? 0, 0);
            _isExact = isDescribed && query.Table is { IsExactCount: true, Rows: not null };
        }

        Start();
    }

    /// <summary>Gets the rows to read.</summary>
    internal TableQuery Query { get; }

    /// <summary>Gets the column names.</summary>
    internal ColumnNames Columns { get; }

    /// <summary>Gets the completion of the first pages.</summary>
    internal Task Ready => _ready.Task;

    /// <summary>Gets the two pages shown last.</summary>
    internal (int Latest, int Previous) Shown
    {
        get
        {
            lock (_gate)
            {
                return _shown;
            }
        }
    }

    /// <summary>Gets the number of rows that a view can address.</summary>
    internal int Count
    {
        get
        {
            lock (_gate)
            {
                return (int)Math.Min(_rows, int.MaxValue);
            }
        }
    }

    /// <summary>Gets the number of pages in memory.</summary>
    internal int Pages
    {
        get
        {
            lock (_gate)
            {
                return _pages.Count;
            }
        }
    }

    /// <summary>Gets a value indicating whether every row is in memory.</summary>
    internal bool IsComplete
    {
        get
        {
            lock (_gate)
            {
                long loaded = 0;
                foreach (var page in _pages.Values)
                {
                    loaded += page.Rows.Length;
                }

                return _isExact && loaded == _rows;
            }
        }
    }

    /// <summary>Gets the current status.</summary>
    internal PageStatus Status
    {
        get
        {
            lock (_gate)
            {
                return new(_rows, _isExact, _error is null && !_isStopped && _wanted.Count != 0, _error);
            }
        }
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        Stop();
        await _closing.CancelAsync().ConfigureAwait(false);
        _ = _ready.TrySetResult();
        await ReleaseAsync().ConfigureAwait(false);
    }

    /// <summary>Gets a row, or requests its page.</summary>
    /// <param name="index">Zero-based row.</param>
    /// <returns>The row, or null while it is loading.</returns>
    internal object?[]? Row(int index)
    {
        var (number, position) = Math.DivRem(index, PageRows);
        object?[]? row = null;
        lock (_gate)
        {
            Follow(number);
            if (_pages.TryGetValue(number, out var page))
            {
                _clock++;
                page.Used = _clock;
                row = position < page.Rows.Length ? page.Rows[position] : null;
            }
            else
            {
                Want(number);
            }
        }

        Start();
        return row;
    }

    /// <summary>Gets a row only when it is in memory.</summary>
    /// <param name="index">Zero-based row.</param>
    /// <returns>The row, or null.</returns>
    internal object?[]? Loaded(int index)
    {
        var (number, position) = Math.DivRem(index, PageRows);
        lock (_gate)
        {
            return _pages.TryGetValue(number, out var page) && position < page.Rows.Length ? page.Rows[position] : null;
        }
    }

    /// <summary>Finds a row among those in memory. Nothing is read for it.</summary>
    /// <param name="matches">Recognizes the row.</param>
    /// <returns>Its zero-based position, or minus one when it is not in memory.</returns>
    internal int Find(Predicate<object?[]> matches)
    {
        KeyValuePair<int, RowPage>[] pages;
        lock (_gate)
        {
            pages = [.. _pages];
        }

        foreach (var (number, page) in pages)
        {
            var position = Array.FindIndex(page.Rows, matches);
            if (position >= 0)
            {
                return (number * PageRows) + position;
            }
        }

        return -1;
    }

    /// <summary>Stops loading. Pages in memory stay available.</summary>
    internal void Stop()
    {
        lock (_gate)
        {
            _isStopped = true;
            _wanted.Clear();
            foreach (var load in _loads.Values)
            {
                _ = load.CancelAsync();
            }

            _loads.Clear();
        }
    }

    /// <summary>Allows pages to be loaded again after <see cref="Stop"/>.</summary>
    internal void Resume()
    {
        lock (_gate)
        {
            _isStopped = false;
        }
    }

    /// <summary>Stops the present reads. What was requested loads after <see cref="Retry"/>.</summary>
    internal void Cancel()
    {
        lock (_gate)
        {
            _error = new OperationCanceledException();
            foreach (var load in _loads.Values)
            {
                _ = load.CancelAsync();
            }

            _loads.Clear();
        }

        _ = _ready.TrySetResult();
    }

    /// <summary>Continues after a failure.</summary>
    internal void Retry()
    {
        lock (_gate)
        {
            _error = null;
        }

        _changed(this, IRowSource.Everything);
        Start();
    }

    /// <summary>Chooses whether the number of rows waits for the exact count. Otherwise it grows with every full page at the end.</summary>
    /// <param name="isHeld">Whether it waits.</param>
    internal void Hold(bool isHeld)
    {
        lock (_gate)
        {
            var before = _rows;
            _isHeld = isHeld;
            foreach (var (number, page) in _pages)
            {
                if (!_isExact)
                {
                    Extend(number, page.Rows.Length);
                }
            }

            if (_rows == before)
            {
                return;
            }
        }

        _changed(this, IRowSource.Everything);
    }

    /// <summary>Keeps the reader open for a read of several pages, also when other rows are shown meanwhile. <see cref="ReleaseAsync"/> has to follow.</summary>
    /// <exception cref="ObjectDisposedException">The reader is closed.</exception>
    internal void Acquire()
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_users == 0, this);
            _users++;
        }
    }

    /// <summary>Closes the reader after its last user.</summary>
    /// <returns>Completion of the change.</returns>
    internal async ValueTask ReleaseAsync()
    {
        lock (_gate)
        {
            _users--;
            if (_users != 0)
            {
                return;
            }
        }

        _closing.Dispose();
        await _reader.DisposeAsync().ConfigureAwait(false);
    }

    /// <summary>Reads rows without keeping them or disturbing the visible pages.</summary>
    /// <param name="offset">Zero-based first row.</param>
    /// <param name="count">Largest number of rows.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The rows.</returns>
    internal async ValueTask<object?[][]> ReadAsync(long offset, int count, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_users == 0, this);
            var (number, position) = Math.DivRem(offset, PageRows);
            if (number <= int.MaxValue && _pages.TryGetValue((int)number, out var page) && position + count <= page.Rows.Length)
            {
                return page.Rows[(int)position..((int)position + count)];
            }

            _users++;
        }

        try
        {
            return await Task.Run(() => _reader.ReadAsync(Query, offset, count, cancellationToken).AsTask(), cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            await ReleaseAsync().ConfigureAwait(false);
        }
    }

    /// <summary>Remembers the pages that the view shows and predicts the next one.</summary>
    /// <param name="page">Page being shown.</param>
    private void Follow(int page)
    {
        if (page == _shown.Latest || page == _shown.Previous)
        {
            return;
        }

        _ahead = page + Math.Sign(page - _shown.Latest);
        _shown = (page, _shown.Latest);
    }

    /// <summary>Puts a page first and drops the oldest request.</summary>
    /// <param name="page">Requested page.</param>
    private void Want(int page)
    {
        if (_isStopped || (_wanted.Count != 0 && _wanted[0] == page))
        {
            return;
        }

        _ = _wanted.Remove(page);
        _wanted.Insert(0, page);
        if (_wanted.Count <= VisiblePages)
        {
            return;
        }

        Abandon(_wanted[^1]);
        _wanted.RemoveAt(_wanted.Count - 1);
    }

    /// <summary>Stops the read of a page that is no longer visible.</summary>
    /// <param name="page">Page.</param>
    private void Abandon(int page)
    {
        if (_loads.Remove(page, out var load))
        {
            _ = load.CancelAsync();
        }
    }

    /// <summary>Starts as many reads as allowed.</summary>
    private void Start()
    {
        while (true)
        {
            int page;
            CancellationTokenSource load;
            lock (_gate)
            {
                page = Next();
                if (page < 0)
                {
                    return;
                }

                load = CancellationTokenSource.CreateLinkedTokenSource(_closing.Token);
                _loads.Add(page, load);
                _running++;
            }

            _ = LoadAsync(page, load);
        }
    }

    /// <summary>Selects the next page to read.</summary>
    /// <returns>The page, or minus one when nothing can start.</returns>
    private int Next()
    {
        if (_isStopped || _error is not null || _loads.Count >= MaximumLoads || _running >= MaximumRunning)
        {
            return -1;
        }

        foreach (var page in _wanted)
        {
            if (!_loads.ContainsKey(page))
            {
                return page;
            }
        }

        return _wanted.Count == 0 ? Ahead() : -1;
    }

    /// <summary>Selects the predicted page once, after the view received everything it shows.</summary>
    /// <returns>The page, or minus one when it is not needed.</returns>
    private int Ahead()
    {
        var page = _ahead;
        _ahead = -1;
        return page >= 0 && (long)page * PageRows < _rows && !_pages.ContainsKey(page) && !_loads.ContainsKey(page) ? page : -1;
    }

    /// <summary>Reads one page.</summary>
    /// <param name="page">Page.</param>
    /// <param name="load">Stops the read.</param>
    /// <returns>The read.</returns>
    private async Task LoadAsync(int page, CancellationTokenSource load)
    {
        RowPage? rows = null;
        Exception? error = null;
        try
        {
            // The values are measured on the same thread.
            rows = new(await Task.Run(() => _reader.ReadAsync(Query, (long)page * PageRows, PageRows, load.Token).AsTask(), load.Token).ConfigureAwait(false));
        }
        catch (Exception exception)
        {
            error = exception;
        }

        await _apply(() => Finish(page, load, rows, error)).ConfigureAwait(false);
    }

    /// <summary>Shows the end of a read, and starts the next one.</summary>
    /// <param name="page">Page.</param>
    /// <param name="load">Token source of the read.</param>
    /// <param name="rows">Rows, or null after a failure.</param>
    /// <param name="error">Failure, or null.</param>
    private void Finish(int page, CancellationTokenSource load, RowPage? rows, Exception? error)
    {
        var isCurrent = Complete(page, load, rows, error);
        Start();
        if (!isCurrent)
        {
            return;
        }

        _changed(this, rows is null ? IRowSource.Everything : page * PageRows);
        CountOnce();
    }

    /// <summary>Records the end of a read.</summary>
    /// <param name="page">Page.</param>
    /// <param name="load">Token source of the read.</param>
    /// <param name="rows">Rows, or null after a failure.</param>
    /// <param name="error">Failure, or null.</param>
    /// <returns>Whether the page was still wanted.</returns>
    private bool Complete(int page, CancellationTokenSource load, RowPage? rows, Exception? error)
    {
        lock (_gate)
        {
            _running--;
            if (!_loads.TryGetValue(page, out var current) || !ReferenceEquals(current, load))
            {
                return false;
            }

            _ = _loads.Remove(page);
            load.Dispose();
            if (rows is not null)
            {
                _ = _wanted.Remove(page);
                Keep(page, rows);
                Extend(page, rows.Rows.Length);
            }
            else
            {
                _error = error;
            }

            if (_wanted.Count == 0 || _error is not null)
            {
                _ = _ready.TrySetResult();
            }

            return true;
        }
    }

    /// <summary>Stores a page and removes the pages that were shown least recently.</summary>
    /// <param name="number">Page.</param>
    /// <param name="page">Rows.</param>
    private void Keep(int number, RowPage page)
    {
        _clock++;
        page.Used = _clock;
        _pages[number] = page;
        _bytes += page.Bytes;
        while (_pages.Count > MaximumPages || (_bytes > MaximumBytes && _pages.Count > VisiblePages))
        {
            var oldest = Oldest();
            _bytes -= _pages[oldest].Bytes;
            _ = _pages.Remove(oldest);
        }
    }

    /// <summary>Finds the page that was shown least recently.</summary>
    /// <returns>Its number.</returns>
    private int Oldest()
    {
        var oldest = 0;
        var used = long.MaxValue;
        foreach (var (number, page) in _pages)
        {
            if (page.Used < used)
            {
                (oldest, used) = (number, page.Used);
            }
        }

        return oldest;
    }

    /// <summary>Learns the number of rows from a page.</summary>
    /// <param name="page">Page.</param>
    /// <param name="length">Rows that it contains.</param>
    private void Extend(int page, int length)
    {
        var start = (long)page * PageRows;
        if (length == PageRows)
        {
            // One more row lets the view move on to the next page while the end is unknown.
            _rows = _isHeld && !_isExact && start < _rows ? _rows : Math.Max(_rows, start + length + (_isExact ? 0 : 1));
        }
        else if (length != 0 || page == 0)
        {
            (_rows, _isExact) = (start + length, true);
        }
        else
        {
            _rows = Math.Min(_rows, start);
        }
    }

    /// <summary>Starts the exact count after the first page, which matters more.</summary>
    private void CountOnce()
    {
        lock (_gate)
        {
            if (_isCounted || _isExact || _isStopped || _error is not null)
            {
                return;
            }

            _isCounted = true;
            _users++;
        }

        _ = CountAsync();
    }

    /// <summary>Counts every row. Paging works without the result, so a failure leaves the estimate.</summary>
    /// <returns>The count.</returns>
    private async Task CountAsync()
    {
        try
        {
            var token = _closing.Token;
            var count = await Task.Run(() => _reader.CountAsync(Query, token).AsTask(), token).ConfigureAwait(false);
            await _apply(() => Learn(count)).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            // The view continues to show the estimate as such.
        }
        finally
        {
            await ReleaseAsync().ConfigureAwait(false);
        }
    }

    /// <summary>Shows the exact number of rows.</summary>
    /// <param name="count">Number that the source counted.</param>
    private void Learn(long count)
    {
        lock (_gate)
        {
            // The last page is newer than the count when it arrived in the meantime.
            (_rows, _isExact) = (_isExact ? _rows : count, true);
        }

        _changed(this, IRowSource.Everything);
    }
}
