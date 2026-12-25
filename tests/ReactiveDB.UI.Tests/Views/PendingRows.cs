// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Results;
using ReactiveUI.Primitives.Signals;

namespace ReactiveDB.UI.Tests.Views;

/// <summary>Rows of a slow source, which arrive when the test says so.</summary>
internal sealed class PendingRows : IRowSource, IDisposable
{
    /// <summary>Announces loaded rows.</summary>
    private readonly Signal<int> _changed = new();

    /// <summary>Whether rows are available.</summary>
    private volatile bool _loaded;

    /// <summary>Initializes a new instance of the <see cref="PendingRows"/> class.</summary>
    /// <param name="count">Number of rows.</param>
    /// <param name="columns">Column names.</param>
    internal PendingRows(int count, params string[] columns)
    {
        Count = count;
        Columns.Set(columns);
    }

    /// <inheritdoc/>
    public ColumnNames Columns { get; } = new();

    /// <inheritdoc/>
    public int Count { get; }

    /// <inheritdoc/>
    public IObservable<int> Changed => _changed;

    /// <summary>Gets the number of row requests since the latest reset, by row.</summary>
    internal Dictionary<int, int> Requests { get; } = [];

    /// <inheritdoc/>
    public object?[]? Row(int index)
    {
        Requests[index] = Requests.GetValueOrDefault(index) + 1;
        return Loaded(index);
    }

    /// <inheritdoc/>
    public object?[]? Loaded(int index)
    {
        if (!_loaded)
        {
            return null;
        }

        var values = new object?[Columns.Current.Length];
        for (var column = 0; column < values.Length; column++)
        {
            values[column] = $"value {index} of column {column}";
        }

        return values;
    }

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Dispose() => _changed.Dispose();

    /// <summary>Makes every row available.</summary>
    internal void Load()
    {
        _loaded = true;
        _changed.OnNext(0);
    }
}
