// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Tracks payload offsets belonging to complete WAL transactions.</summary>
/// <param name="basePages">The page count in the database before WAL replay.</param>
/// <param name="lockPage">Reserved lock-byte page, which has no WAL payload.</param>
internal sealed class SqliteWalIndex(uint basePages, uint lockPage)
{
    /// <summary>Latest payload per page in the active transaction.</summary>
    private readonly Dictionary<uint, long> _pending = [];

    /// <summary>Latest committed payload per page.</summary>
    private readonly Dictionary<uint, long> _committed = [];

    /// <summary>Gets the page count at the last complete transaction.</summary>
    internal uint PageCount { get; private set; } = basePages;

    /// <summary>Adds a validated frame and publishes its transaction when it commits.</summary>
    /// <param name="page">The one-based database page number.</param>
    /// <param name="databaseSize">The committed page count, or zero for a noncommit frame.</param>
    /// <param name="offset">The WAL payload offset.</param>
    /// <exception cref="InvalidDataException">A page number, committed size, or growth range is invalid.</exception>
    internal void Add(uint page, uint databaseSize, long offset)
    {
        if (page is 0 or uint.MaxValue || page == lockPage || databaseSize == uint.MaxValue)
        {
            throw new InvalidDataException("The WAL contains an invalid page number or database size.");
        }

        // Most telemetry commits replace a single existing leaf page.
        if (databaseSize == PageCount && _pending.Count == 0)
        {
            if (page <= databaseSize)
            {
                _committed[page] = offset;
            }

            return;
        }

        _pending[page] = offset;
        if (databaseSize == 0)
        {
            return;
        }

        Commit(databaseSize);
    }

    /// <summary>Discards frames belonging to an incomplete trailing transaction.</summary>
    internal void Finish()
    {
        _pending.Clear();
        _pending.TrimExcess();
    }

    /// <summary>Finds the latest committed WAL payload for a database page.</summary>
    /// <param name="page">The one-based database page number.</param>
    /// <param name="offset">The payload offset when found.</param>
    /// <returns>Whether the page has a committed WAL payload.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal bool TryGetOffset(uint page, out long offset) => _committed.TryGetValue(page, out offset);

    /// <summary>Applies a transaction with multiple frames or a changed database size.</summary>
    /// <param name="databaseSize">Final page count.</param>
    private void Commit(uint databaseSize)
    {
        if (databaseSize > PageCount)
        {
            ValidateGrowth(databaseSize);
        }
        else if (databaseSize < PageCount)
        {
            Truncate(databaseSize);
        }

        foreach (var frame in _pending)
        {
            if (frame.Key > databaseSize)
            {
                continue;
            }

            _committed[frame.Key] = frame.Value;
        }

        PageCount = databaseSize;
        _pending.Clear();
    }

    /// <summary>Requires a payload for each newly addressable data page.</summary>
    /// <param name="size">Logical size after commit.</param>
    /// <exception cref="InvalidDataException">The transaction omitted data pages.</exception>
    private void ValidateGrowth(uint size)
    {
        var supplied = lockPage > PageCount && lockPage <= size ? 1U : 0U;
        foreach (var page in _pending.Keys)
        {
            if (page > PageCount && page <= size)
            {
                supplied++;
            }
        }

        if (supplied != size - PageCount)
        {
            throw new InvalidDataException("The WAL transaction omits newly allocated database pages.");
        }
    }

    /// <summary>Forgets pages removed by a shrinking transaction.</summary>
    /// <param name="size">Logical size after commit.</param>
    private void Truncate(uint size)
    {
        foreach (var page in _committed.Keys)
        {
            if (page > size)
            {
                _ = _committed.Remove(page);
            }
        }
    }
}
