// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveUI.Primitives.Signals;

namespace ReactiveDB.UI.Data.Results;

/// <summary>A small list of rows that can be replaced, such as history, sessions or settings.</summary>
internal sealed class RowList : IRowSource, IDisposable
{
    /// <summary>Announces replacements.</summary>
    private readonly Signal<int> _changed = new();

    /// <summary>Current rows.</summary>
    private object?[][] _rows = [];

    /// <summary>Initializes a new instance of the <see cref="RowList"/> class.</summary>
    /// <param name="columns">Column names.</param>
    internal RowList(params string[] columns) => Columns.Set(columns);

    /// <inheritdoc/>
    public ColumnNames Columns { get; } = new();

    /// <inheritdoc/>
    public int Count => Volatile.Read(ref _rows).Length;

    /// <inheritdoc/>
    public bool IsLocal => true;

    /// <inheritdoc/>
    public IObservable<int> Changed => _changed;

    /// <inheritdoc/>
    public object?[]? Row(int index)
    {
        // A replacement on another thread can leave the caller with an index that no longer exists.
        var rows = Volatile.Read(ref _rows);
        return (uint)index < (uint)rows.Length ? rows[index] : null;
    }

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Dispose() => _changed.Dispose();

    /// <summary>Replaces every row.</summary>
    /// <param name="rows">New rows in column order, owned by the list.</param>
    internal void Replace(params object?[][] rows)
    {
        Volatile.Write(ref _rows, rows);
        _changed.OnNext(IRowSource.Everything);
    }

    /// <summary>Replaces the columns and every row.</summary>
    /// <param name="columns">New column names.</param>
    /// <param name="rows">New rows in column order, owned by the list.</param>
    internal void Replace(string[] columns, object?[][] rows)
    {
        Volatile.Write(ref _rows, []);
        Columns.Set(columns);
        Replace(rows);
    }
}
