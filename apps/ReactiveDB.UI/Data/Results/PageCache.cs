// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Results;

/// <summary>Keeps the most recently used decoded pages of one run.</summary>
/// <param name="limit">Encoded bytes of the pages to keep. Decoded rows need about five times as much memory.</param>
internal sealed class PageCache(long limit)
{
    /// <summary>Pages kept even when each of them is larger than the limit, because a view can show the end of one and the start of the next.</summary>
    private const int MinimumPages = 2;

    /// <summary>Protects the pages.</summary>
    private readonly Lock _gate = new();

    /// <summary>Pages by address.</summary>
    private readonly Dictionary<long, LinkedListNode<(long Address, object?[][] Rows, int Bytes)>> _pages = [];

    /// <summary>Pages by age, newest first.</summary>
    private readonly LinkedList<(long Address, object?[][] Rows, int Bytes)> _recent = [];

    /// <summary>Encoded size of the pages.</summary>
    private long _bytes;

    /// <summary>Finds a page and marks it as used.</summary>
    /// <param name="address">Page address.</param>
    /// <returns>Decoded rows, or null.</returns>
    internal object?[][]? Find(long address)
    {
        lock (_gate)
        {
            if (!_pages.TryGetValue(address, out var node))
            {
                return null;
            }

            if (_recent.First != node)
            {
                _recent.Remove(node);
                _recent.AddFirst(node);
            }

            return node.Value.Rows;
        }
    }

    /// <summary>Reports whether a page is present without marking it as used.</summary>
    /// <param name="address">Page address.</param>
    /// <returns>Whether the page is decoded.</returns>
    internal bool Contains(long address)
    {
        lock (_gate)
        {
            return _pages.ContainsKey(address);
        }
    }

    /// <summary>Adds a page and removes the oldest ones beyond the limit.</summary>
    /// <param name="address">Page address.</param>
    /// <param name="rows">Decoded rows.</param>
    /// <param name="bytes">Encoded size.</param>
    internal void Add(long address, object?[][] rows, int bytes)
    {
        lock (_gate)
        {
            if (_pages.ContainsKey(address))
            {
                return;
            }

            _pages.Add(address, _recent.AddFirst((address, rows, bytes)));
            _bytes += bytes;
            while (_bytes > limit && _recent.Count > MinimumPages && _recent.Last is { } last)
            {
                _recent.RemoveLast();
                _ = _pages.Remove(last.Value.Address);
                _bytes -= last.Value.Bytes;
            }
        }
    }

    /// <summary>Releases every page.</summary>
    internal void Clear()
    {
        lock (_gate)
        {
            _pages.Clear();
            _recent.Clear();
            _bytes = 0;
        }
    }
}
