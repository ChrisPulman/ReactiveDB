// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Matches a forward row scan with the ascending positions of a deletion vector.</summary>
internal sealed class RawDeletionCursor : IDisposable
{
    /// <summary>Ascending deleted positions.</summary>
    private readonly IEnumerator<long> _positions;

    /// <summary>Next deleted position, or a negative value after the last one.</summary>
    private long _next;

    /// <summary>Position of the next physical row.</summary>
    private long _row;

    /// <summary>Initializes a new instance of the <see cref="RawDeletionCursor"/> class.</summary>
    /// <param name="bitmap">Validated deletion vector.</param>
    internal RawDeletionCursor(RawDeletionBitmap bitmap)
    {
        _positions = bitmap.Positions().GetEnumerator();
        Advance();
    }

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Dispose() => _positions.Dispose();

    /// <summary>Consumes the next physical row.</summary>
    /// <returns>Whether the row is deleted.</returns>
    internal bool Skip()
    {
        var deleted = _row == _next;
        _row++;
        if (deleted)
        {
            Advance();
        }

        return deleted;
    }

    /// <summary>Requires that every deleted position was present in the data file.</summary>
    /// <exception cref="FormatException">The deletion vector marks a row after the end of the file.</exception>
    internal void Complete()
    {
        if (_next >= 0)
        {
            throw new FormatException("A deletion vector marks a row after the end of its data file.");
        }
    }

    /// <summary>Loads the next deleted position.</summary>
    private void Advance() => _next = _positions.MoveNext() ? _positions.Current : -1;
}
