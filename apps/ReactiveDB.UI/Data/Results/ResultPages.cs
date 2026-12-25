// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics.CodeAnalysis;
using ReactiveUI.Primitives.Signals;

namespace ReactiveDB.UI.Data.Results;

/// <summary>Rows of one result. The newest rows stay as they are; earlier ones are encoded in pages, in memory or in a temporary file.</summary>
/// <remarks>One thread adds rows while any number of threads read them.</remarks>
internal sealed class ResultPages : IRowSource, IDisposable
{
    /// <summary>Most rows in a page.</summary>
    internal const int PageRows = 256;

    /// <summary>Encoded size at which a page ends.</summary>
    private const int PageBytes = 64 * 1024;

    /// <summary>Largest buffer kept after a page was stored.</summary>
    private const int RetainedBytes = PageBytes * 4;

    /// <summary>Largest page decoded on the calling thread, which takes well under a millisecond.</summary>
    private const int ImmediateBytes = PageBytes * 4;

    /// <summary>Pages waiting to be loaded. Older requests are dropped, because a view asks again for the rows it still shows.</summary>
    private const int MaximumRequests = 8;

    /// <summary>First size of the page directory.</summary>
    private const int InitialPages = 4;

    /// <summary>Protects the directory, the newest rows and the requests. Never held during decoding or file access.</summary>
    private readonly Lock _gate = new();

    /// <summary>Encoded pages, shared with the other results of a run.</summary>
    private readonly ResultStorage _storage;

    /// <summary>Whether this instance releases the storage.</summary>
    private readonly bool _ownsStorage;

    /// <summary>Encodes the newest rows.</summary>
    private readonly CellWriter _writer = new();

    /// <summary>Announces loaded pages.</summary>
    private readonly Signal<int> _changed = new();

    /// <summary>Requested pages, newest last.</summary>
    private readonly List<int> _requests = [];

    /// <summary>Page directory.</summary>
    private ResultPage[] _pages = new ResultPage[InitialPages];

    /// <summary>Used entries of the directory.</summary>
    private int _pageCount;

    /// <summary>Newest rows, replaced when they become a page.</summary>
    private object?[][] _tail = new object?[PageRows][];

    /// <summary>First row in <see cref="_tail"/>.</summary>
    private int _tailStart;

    /// <summary>Published row count.</summary>
    private int _count;

    /// <summary>Whether a worker is loading pages.</summary>
    private bool _loading;

    /// <summary>Whether the rows were released.</summary>
    private volatile bool _disposed;

    /// <summary>Initializes a new instance of the <see cref="ResultPages"/> class with its own storage.</summary>
    /// <param name="columns">Column names shared with the producer.</param>
    internal ResultPages(ColumnNames columns)
        : this(columns, new()) => _ownsStorage = true;

    /// <summary>Initializes a new instance of the <see cref="ResultPages"/> class.</summary>
    /// <param name="columns">Column names shared with the producer.</param>
    /// <param name="storage">Storage shared by the results of a run and released by its owner.</param>
    internal ResultPages(ColumnNames columns, ResultStorage storage)
    {
        Columns = columns;
        _storage = storage;
    }

    /// <inheritdoc/>
    public ColumnNames Columns { get; }

    /// <inheritdoc/>
    public int Count => Volatile.Read(ref _count);

    /// <inheritdoc/>
    public bool IsLocal => true;

    /// <inheritdoc/>
    public IObservable<int> Changed => _changed;

    /// <summary>Gets the reason why no more rows can be stored, or null.</summary>
    internal string? Problem { get; private set; }

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public object?[]? Row(int index) => Find(index, true);

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public IAsyncEnumerable<object?[]> ScanAsync(int from, int to, CancellationToken cancellationToken) => Scan(from, to, cancellationToken).ToAsyncEnumerable();

    /// <inheritdoc/>
    public void Dispose()
    {
        _disposed = true;
        _changed.Dispose();
        if (_ownsStorage)
        {
            _storage.Dispose();
        }
    }

    /// <summary>Gets a row without waiting. A missing row starts loading.</summary>
    /// <param name="index">Zero-based row below <see cref="Count"/>.</param>
    /// <param name="isSteady">Whether the rows beside it are likely to be read next.</param>
    /// <returns>The values in column order, or null while they are loading.</returns>
    internal object?[]? Find(int index, bool isSteady)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Count);
        if (_disposed)
        {
            return null;
        }

        if (!TryLocate(index, out var row, out var number, out var page))
        {
            return row;
        }

        if (_storage.Cache.Find(page.Address) is { } rows)
        {
            if (isSteady)
            {
                Prefetch(number + 1);
                Prefetch(number - 1);
            }

            return rows[index - page.First];
        }

        if (ResultStorage.IsInMemory(page.Address) && page.Length <= ImmediateBytes)
        {
            return DecodeOpen(page)?[index - page.First];
        }

        Request(number);
        return null;
    }

    /// <summary>Appends a row and then publishes it to readers. Only one producer can call this method.</summary>
    /// <param name="row">Row values owned by this instance.</param>
    /// <returns>Whether the row was stored. After a refusal, <see cref="Problem"/> gives the reason and the earlier rows stay readable.</returns>
    internal bool Add(object?[] row)
    {
        if (Problem is not null)
        {
            return false;
        }

        Encode(row);
        var index = _count - _tailStart;
        _tail[index] = row;
        Volatile.Write(ref _count, _count + 1);
        if (index + 1 == PageRows || _writer.Count >= PageBytes)
        {
            Seal(index + 1);
        }

        return true;
    }

    /// <summary>Releases the memory needed to add rows. Call it after the last row.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Complete() => _writer.Clear(0);

    /// <summary>Gets a value, treating columns discovered after the row as null.</summary>
    /// <param name="row">Zero-based row.</param>
    /// <param name="column">Zero-based column.</param>
    /// <returns>The stored value, or null while its page is loading.</returns>
    internal object? Cell(int row, int column) => Row(row) is { } values && column < values.Length ? values[column] : null;

    /// <summary>Reads consecutive rows in order without disturbing the pages kept for a view.</summary>
    /// <param name="from">First row.</param>
    /// <param name="to">Row after the last one.</param>
    /// <param name="cancellationToken">Stops reading.</param>
    /// <returns>The rows.</returns>
    internal IEnumerable<object?[]> Scan(int from, int to, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(from);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(to, Count);
        return ScanPages(from, to, cancellationToken);
    }

    /// <summary>Decodes the pages of consecutive rows.</summary>
    /// <param name="from">First row.</param>
    /// <param name="to">Row after the last one.</param>
    /// <param name="cancellationToken">Stops reading.</param>
    /// <returns>The rows.</returns>
    /// <exception cref="ObjectDisposedException">The result was closed while it was read.</exception>
    private IEnumerable<object?[]> ScanPages(int from, int to, CancellationToken cancellationToken)
    {
        for (var index = from; index < to;)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (!TryLocate(index, out var row, out _, out var page))
            {
                yield return row!;
                index++;
                continue;
            }

            var rows = _storage.Cache.Find(page.Address) ?? Decode(page, false);
            var end = Math.Min(to, page.First + page.Rows);
            for (; index < end; index++)
            {
                yield return rows[index - page.First];
            }
        }
    }

    /// <summary>Encodes a row, removing its bytes when a value cannot be encoded.</summary>
    /// <param name="row">Values.</param>
    private void Encode(object?[] row)
    {
        var start = _writer.Count;
        try
        {
            CellCodec.Write(_writer, row);
        }
        catch
        {
            _writer.Truncate(start);
            throw;
        }
    }

    /// <summary>Turns the newest rows into a page.</summary>
    /// <param name="rows">Number of rows.</param>
    private void Seal(int rows)
    {
        ResultPage page;
        try
        {
            page = new(_tailStart, rows, _writer.Count, _storage.Store(_writer.Written));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // The rows stay readable where they are, but no later row fits.
            Problem = ResultStorage.Explain(error);
            return;
        }

        lock (_gate)
        {
            if (_pageCount == _pages.Length)
            {
                Array.Resize(ref _pages, _pageCount << 1);
            }

            _pages[_pageCount] = page;
            _pageCount++;
            _tailStart += rows;
            _tail = new object?[PageRows][];
        }

        _writer.Clear(RetainedBytes);
    }

    /// <summary>Finds a row among the newest rows, or the page that holds it.</summary>
    /// <param name="index">Published row.</param>
    /// <param name="row">The row when it is not in a page.</param>
    /// <param name="number">Page number.</param>
    /// <param name="page">Page location.</param>
    /// <returns>Whether the row is in a page.</returns>
    private bool TryLocate(int index, [NotNullWhen(false)] out object?[]? row, out int number, out ResultPage page)
    {
        row = null;
        number = -1;
        page = default;
        lock (_gate)
        {
            if (index >= _tailStart)
            {
                row = _tail[index - _tailStart];
                return false;
            }

            var low = 0;
            var high = _pageCount - 1;
            while (low < high)
            {
                var middle = (low + high + 1) >>> 1;
                if (_pages[middle].First <= index)
                {
                    low = middle;
                }
                else
                {
                    high = middle - 1;
                }
            }

            number = low;
            page = _pages[low];
            return true;
        }
    }

    /// <summary>Decodes a page.</summary>
    /// <param name="page">Location.</param>
    /// <param name="keep">Whether to keep the rows for the next request.</param>
    /// <returns>Its rows.</returns>
    private object?[][] Decode(in ResultPage page, bool keep)
    {
        var reader = new CellReader(_storage.Read(page));
        var rows = new object?[page.Rows][];
        for (var index = 0; index < rows.Length; index++)
        {
            rows[index] = CellCodec.Read(ref reader);
        }

        if (keep)
        {
            _storage.Cache.Add(page.Address, rows, page.Length);
        }

        return rows;
    }

    /// <summary>Decodes a page for a view, which can ask while another thread closes the result.</summary>
    /// <param name="page">Location.</param>
    /// <returns>Its rows, or null when the result was closed.</returns>
    private object?[][]? DecodeOpen(in ResultPage page)
    {
        try
        {
            return Decode(page, true);
        }
        catch (ObjectDisposedException)
        {
            return null;
        }
    }

    /// <summary>Loads a neighboring page before the view reaches it, so that steady scrolling shows no gaps.</summary>
    /// <param name="number">Page number, which can be outside the directory.</param>
    private void Prefetch(int number)
    {
        ResultPage page;
        lock (_gate)
        {
            if (number < 0 || number >= _pageCount)
            {
                return;
            }

            page = _pages[number];
        }

        if (page.Length <= ImmediateBytes && !ResultStorage.IsInMemory(page.Address) && !_storage.Cache.Contains(page.Address))
        {
            Request(number);
        }
    }

    /// <summary>Asks for a page and starts the worker when none is running.</summary>
    /// <param name="number">Page number.</param>
    private void Request(int number)
    {
        lock (_gate)
        {
            if (_requests.Contains(number))
            {
                return;
            }

            if (_requests.Count == MaximumRequests)
            {
                _requests.RemoveAt(0);
            }

            _requests.Add(number);
            if (_loading)
            {
                return;
            }

            _loading = true;
        }

        _ = Task.Run(Load);
    }

    /// <summary>Loads requested pages, newest request first, until none is left.</summary>
    private void Load()
    {
        try
        {
            while (TryTake(out var page))
            {
                if (!_storage.Cache.Contains(page.Address))
                {
                    LoadPage(page);
                }

                _changed.OnNext(page.First);
            }
        }
        catch (ObjectDisposedException)
        {
            // The result was closed while a page was loading, so nobody waits for it.
            lock (_gate)
            {
                _requests.Clear();
            }
        }
    }

    /// <summary>Loads one page. A page that cannot be read is shown as an explanation instead of loading forever.</summary>
    /// <param name="page">Location.</param>
    private void LoadPage(in ResultPage page)
    {
        try
        {
            _ = Decode(page, true);
        }
        catch (IOException error)
        {
            var rows = new object?[page.Rows][];
            Array.Fill(rows, [new StoredText(nameof(IOException), $"This row cannot be read: {error.Message}", false)]);
            _storage.Cache.Add(page.Address, rows, page.Length);
        }
    }

    /// <summary>Takes the newest request.</summary>
    /// <param name="page">Location of the requested page.</param>
    /// <returns>Whether a request was waiting. Otherwise the worker ends.</returns>
    private bool TryTake(out ResultPage page)
    {
        lock (_gate)
        {
            _loading = _requests.Count != 0 && !_disposed;
            if (!_loading)
            {
                page = default;
                return false;
            }

            page = _pages[_requests[^1]];
            _requests.RemoveAt(_requests.Count - 1);
            return true;
        }
    }
}
