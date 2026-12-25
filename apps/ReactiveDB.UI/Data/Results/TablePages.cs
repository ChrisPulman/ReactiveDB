// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using ReactiveDB.UI.Data.Schema;
using ReactiveUI.Primitives.Signals;

namespace ReactiveDB.UI.Data.Results;

/// <summary>Any relation shown as one list, although only a few pages around the visible rows are in memory.</summary>
internal sealed class TablePages : IRowSource, IDisposable, IAsyncDisposable
{
    /// <summary>Opens a reader on the current state of the source.</summary>
    private readonly Func<IRelationReader> _open;

    /// <summary>Runs whatever changes the rows on the thread that uses them.</summary>
    private readonly Func<Action, Task> _apply;

    /// <summary>Guards the replacement of pages.</summary>
    private readonly Lock _gate = new();

    /// <summary>Keeps announcements in order and ends them before the signals close. Handlers must not wait for another thread.</summary>
    private readonly Lock _announcing = new();

    /// <summary>Announces rows that arrived.</summary>
    private readonly Signal<int> _changed = new();

    /// <summary>Pages being shown.</summary>
    private PageSet _shown;

    /// <summary>Pages that replace the shown ones when their first rows arrive, or null.</summary>
    private PageSet? _next;

    /// <summary>Why the last refresh failed, or null.</summary>
    private Exception? _refreshError;

    /// <summary>Latest replacement of the rows.</summary>
    private Task _replacing = Task.CompletedTask;

    /// <summary>Whether the number of rows waits for the exact count.</summary>
    private bool _isHeld;

    /// <summary>Number of times that other pages took the place of the shown ones.</summary>
    private int _version;

    /// <summary>Whether the pages are closed.</summary>
    private volatile bool _isClosed;

    /// <summary>Initializes a new instance of the <see cref="TablePages"/> class and starts loading the first page.</summary>
    /// <param name="open">Opens a reader on the current state of the source.</param>
    /// <param name="query">Rows to show.</param>
    /// <param name="apply">
    /// Runs whatever changes the rows on the thread that uses them, so that a row keeps its place while something is done with it. Without it, any thread changes them.
    /// </param>
    internal TablePages(Func<IRelationReader> open, TableQuery query, Func<Action, Task>? apply = null)
    {
        _open = open;
        _apply = apply ?? ApplyAsync;
        Status = new(new(0, false, true, null));
        _shown = new(open(), query, default, true, Publish, _apply);
        UpdateStatus();
    }

    /// <inheritdoc/>
    public ColumnNames Columns => Shown.Columns;

    /// <inheritdoc/>
    public int Count => Shown.Count;

    /// <inheritdoc/>
    public bool HasMore => !Shown.Status.IsExact;

    /// <inheritdoc/>
    public IObservable<int>? Changed => _changed;

    /// <summary>Gets the number of rows, the progress and the latest failure.</summary>
    internal StateSignal<PageStatus> Status { get; }

    /// <summary>Gets the latest query, which can still be loading.</summary>
    internal TableQuery Query
    {
        get
        {
            lock (_gate)
            {
                return (_next ?? _shown).Query;
            }
        }
    }

    /// <summary>Gets the number of pages in memory.</summary>
    internal int Pages => Shown.Pages;

    /// <summary>Gets a value indicating whether every row is in memory.</summary>
    internal bool IsComplete => Shown.IsComplete;

    /// <summary>Gets the number of times that all rows were replaced. While it stays the same, a row keeps its position.</summary>
    internal int Version => Volatile.Read(ref _version);

    /// <summary>Gets a value indicating whether the rows of another query are on their way, while those of the earlier one are still shown.</summary>
    internal bool IsReplacing
    {
        get
        {
            lock (_gate)
            {
                return _next is { } next && !ReferenceEquals(next.Query, _shown.Query);
            }
        }
    }

    /// <summary>Gets the query of the rows that are shown. A place has another meaning in the rows of another query.</summary>
    internal TableQuery ShownQuery => Shown.Query;

    /// <summary>Gets the pages being shown.</summary>
    private PageSet Shown => Volatile.Read(ref _shown);

    /// <inheritdoc/>
    public void Dispose() => _ = DisposeAsync().AsTask();

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        PageSet? next;
        lock (_gate)
        {
            if (_isClosed)
            {
                return;
            }

            _isClosed = true;
            (next, _next) = (_next, null);
        }

        await _shown.DisposeAsync().ConfigureAwait(false);
        if (next is not null)
        {
            await next.DisposeAsync().ConfigureAwait(false);
        }

        lock (_announcing)
        {
            _changed.Dispose();
            Status.Dispose();
        }
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public object?[]? Row(int index) => Shown.Row(index);

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public object?[]? Loaded(int index) => Shown.Loaded(index);

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public IAsyncEnumerable<object?[]> ScanAsync(int from, int to, CancellationToken cancellationToken) => ReadAsync(from, to - from, cancellationToken);

    /// <summary>Finds a row among those in memory. Nothing is read for it, however large the table is.</summary>
    /// <param name="matches">Recognizes the row.</param>
    /// <returns>Its zero-based position, or minus one when it is not in memory.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal int Find(Predicate<object?[]> matches) => Shown.Find(matches);

    /// <summary>Shows other rows, for example after the order or a filter changed. The current rows stay visible until the new ones arrive, but load nothing more.</summary>
    /// <param name="query">Rows to show.</param>
    internal void Show(TableQuery query)
    {
        Shown.Stop();
        Replace(query, default, false);
    }

    /// <summary>Reads the current state of the source again and keeps the position.</summary>
    internal void Refresh()
    {
        if (IsReplacing)
        {
            Replace(Query, default, false);
            return;
        }

        var shown = Shown;
        Replace(Query, shown.Shown, true, shown.Count);
    }

    /// <summary>Stops loading. Rows that were about to be replaced stay, and others can be requested with <see cref="Retry"/>.</summary>
    /// <returns>Whether the rows of the earlier query stay.</returns>
    internal bool Cancel()
    {
        PageSet? retired;
        bool keeps;
        lock (_gate)
        {
            (retired, _next) = (_next, null);
            keeps = retired is not null && _shown.Pages != 0;
            if (retired is not null && !keeps)
            {
                // Nothing of the earlier query had arrived, so the latest one takes its place.
                var latest = retired;
                retired = _shown;
                Volatile.Write(ref _shown, latest);
                _ = Interlocked.Increment(ref _version);
            }
        }

        if (keeps)
        {
            Shown.Resume();
        }
        else
        {
            Shown.Cancel();
        }

        _ = retired?.DisposeAsync().AsTask();
        Publish(Shown, IRowSource.Everything);
        return keeps;
    }

    /// <summary>Waits until the rows requested last are shown or could not be read.</summary>
    /// <returns>Completion of the first rows.</returns>
    internal async Task ArriveAsync()
    {
        await _replacing.ConfigureAwait(false);
        await Shown.Ready.ConfigureAwait(false);
    }

    /// <summary>Continues after a failure.</summary>
    internal void Retry()
    {
        bool refreshes;
        lock (_gate)
        {
            refreshes = _refreshError is not null;
        }

        if (refreshes)
        {
            Refresh();
            return;
        }

        Shown.Retry();
    }

    /// <summary>
    /// Chooses whether the number of rows stays as it is until the source has counted them. New rows come after the last known one,
    /// and would move away with every page that is read below them.
    /// </summary>
    /// <param name="isHeld">Whether it stays. Otherwise it grows with the pages.</param>
    internal void Hold(bool isHeld)
    {
        PageSet shown;
        PageSet? next;
        lock (_gate)
        {
            if (_isHeld == isHeld || _isClosed)
            {
                return;
            }

            _isHeld = isHeld;
            (shown, next) = (_shown, _next);
        }

        shown.Hold(isHeld);
        next?.Hold(isHeld);
    }

    /// <summary>Gets a row, waiting for it when it is not in memory.</summary>
    /// <param name="index">Zero-based row.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The row, or null when it no longer exists.</returns>
    internal async ValueTask<object?[]?> RowAsync(int index, CancellationToken cancellationToken) =>
        await Shown.ReadAsync(index, 1, cancellationToken).ConfigureAwait(false) is [var row, ..] ? row : null;

    /// <summary>Streams rows without keeping them, for example to copy or export a long selection.</summary>
    /// <param name="offset">Zero-based first row.</param>
    /// <param name="count">Largest number of rows.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The rows in order.</returns>
    internal async IAsyncEnumerable<object?[]> ReadAsync(long offset, long count, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        // The set stays the same and open while the view moves on, so that every row belongs to one state of the source.
        PageSet set;
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_isClosed, this);
            set = _shown;
            set.Acquire();
        }

        try
        {
            var end = offset + count;
            while (offset < end)
            {
                ObjectDisposedException.ThrowIf(_isClosed, this);
                var size = (int)Math.Min(PageSet.PageRows - (offset % PageSet.PageRows), end - offset);
                var rows = await set.ReadAsync(offset, size, cancellationToken).ConfigureAwait(false);
                foreach (var row in rows)
                {
                    yield return row;
                }

                offset = rows.Length < size ? end : offset + size;
            }
        }
        finally
        {
            await set.ReleaseAsync().ConfigureAwait(false);
        }
    }

    /// <summary>Runs a change on the present thread.</summary>
    /// <param name="change">Change.</param>
    /// <returns>Completion of the change.</returns>
    private static Task ApplyAsync(Action change)
    {
        change();
        return Task.CompletedTask;
    }

    /// <summary>Starts loading other pages.</summary>
    /// <param name="query">Rows to show.</param>
    /// <param name="first">Pages to load first.</param>
    /// <param name="keeps">Whether a failure leaves the current rows in place.</param>
    /// <param name="known">Number of the same rows a moment ago, or minus one. Without it, the end of the list and the rows near it would move until they are counted.</param>
    private void Replace(TableQuery query, (int Latest, int Previous) first, bool keeps, int known = -1)
    {
        // Rows can have been added or deleted since the table was described.
        var next = new PageSet(_open(), query, first, false, Publish, _apply, known);
        PageSet? abandoned;
        lock (_gate)
        {
            _refreshError = null;
            (abandoned, _next) = _isClosed ? (next, null) : (_next, next);
        }

        _ = abandoned?.DisposeAsync().AsTask();
        next.Hold(_isHeld);
        UpdateStatus();
        _replacing = SwapAsync(next, keeps);
    }

    /// <summary>Shows other pages when their first rows arrived.</summary>
    /// <param name="next">New pages.</param>
    /// <param name="keeps">Whether a failure leaves the current rows in place.</param>
    /// <returns>Completion of the change.</returns>
    private async Task SwapAsync(PageSet next, bool keeps)
    {
        await next.Ready.ConfigureAwait(false);
        PageSet? retired = null;
        await _apply(() => retired = Swap(next, keeps)).ConfigureAwait(false);
        if (retired is not null)
        {
            await retired.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <summary>Shows other pages, unless they are not wanted any more.</summary>
    /// <param name="next">New pages.</param>
    /// <param name="keeps">Whether a failure leaves the current rows in place.</param>
    /// <returns>The pages that are not needed any more, or null.</returns>
    private PageSet? Swap(PageSet next, bool keeps)
    {
        var error = next.Status.Error;
        PageSet retired;
        lock (_gate)
        {
            if (!ReferenceEquals(_next, next))
            {
                return null;
            }

            _next = null;
            if (keeps && error is not null)
            {
                _refreshError = error;
                retired = next;
            }
            else
            {
                retired = _shown;
                Volatile.Write(ref _shown, next);
                _ = Interlocked.Increment(ref _version);
            }
        }

        Publish(Shown, IRowSource.Everything);
        return retired;
    }

    /// <summary>Announces a change of the visible pages.</summary>
    /// <param name="set">Pages that changed.</param>
    /// <param name="first">First row that arrived, or minus one.</param>
    private void Publish(PageSet set, int first)
    {
        lock (_announcing)
        {
            if (_isClosed || !ReferenceEquals(set, Shown))
            {
                return;
            }

            UpdateStatus();
            _changed.OnNext(first);
        }
    }

    /// <summary>Publishes the status of the visible pages.</summary>
    private void UpdateStatus()
    {
        lock (_announcing)
        {
            if (_isClosed)
            {
                return;
            }

            PageStatus status;
            lock (_gate)
            {
                status = _shown.Status;
                status = status with { IsLoading = status.IsLoading || _next is not null, Error = _refreshError ?? status.Error };
            }

            if (status != Status.Value)
            {
                Status.Value = status;
            }
        }
    }
}
