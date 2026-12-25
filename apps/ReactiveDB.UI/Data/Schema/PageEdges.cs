// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Schema;

/// <summary>Remembers the rows at the borders of the latest pages, so that the next page can start from a key instead of counting rows.</summary>
internal sealed class PageEdges
{
    /// <summary>Largest number of borders kept.</summary>
    private const int Capacity = 512;

    /// <summary>Guards the collections, because pages load at the same time.</summary>
    private readonly Lock _gate = new();

    /// <summary>Row before each offset.</summary>
    private readonly Dictionary<long, object?[]> _before = [];

    /// <summary>Row at each offset.</summary>
    private readonly Dictionary<long, object?[]> _at = [];

    /// <summary>Remembers the first and last row of a page.</summary>
    /// <param name="offset">Offset of the first row.</param>
    /// <param name="rows">Rows of the page.</param>
    internal void Add(long offset, object?[][] rows)
    {
        if (rows.Length == 0)
        {
            return;
        }

        lock (_gate)
        {
            if (_at.Count >= Capacity)
            {
                _at.Clear();
                _before.Clear();
            }

            _at[offset] = rows[0];
            _before[offset + rows.Length] = rows[^1];
        }
    }

    /// <summary>Finds the row before an offset.</summary>
    /// <param name="offset">Offset of a page.</param>
    /// <returns>The row, or null when it is not known.</returns>
    internal object?[]? Before(long offset)
    {
        lock (_gate)
        {
            return _before.GetValueOrDefault(offset);
        }
    }

    /// <summary>Finds the row at an offset.</summary>
    /// <param name="offset">Offset of a row.</param>
    /// <returns>The row, or null when it is not known.</returns>
    internal object?[]? At(long offset)
    {
        lock (_gate)
        {
            return _at.GetValueOrDefault(offset);
        }
    }
}
