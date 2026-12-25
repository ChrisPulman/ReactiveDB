// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Results;
using ReactiveUI.Primitives.Signals;

namespace ReactiveDB.UI.Tests.Data.Editing;

/// <summary>Stored rows that a test can replace, and of which only the first ones are loaded.</summary>
internal sealed class MemoryRows : IRowSource, IDisposable
{
    /// <summary>Announces other rows.</summary>
    private readonly Signal<int> _changed = new();

    /// <summary>Initializes a new instance of the <see cref="MemoryRows"/> class.</summary>
    /// <param name="columns">Column names.</param>
    /// <param name="rows">Rows.</param>
    /// <param name="loaded">Number of rows in memory.</param>
    internal MemoryRows(string[] columns, object?[][] rows, int loaded = int.MaxValue)
    {
        Columns.Set(columns);
        Rows = rows;
        InMemory = loaded;
    }

    /// <inheritdoc/>
    public ColumnNames Columns { get; } = new();

    /// <inheritdoc/>
    public int Count => Rows.Length;

    /// <inheritdoc/>
    public IObservable<int>? Changed => _changed;

    /// <summary>Gets the rows.</summary>
    internal object?[][] Rows { get; private set; }

    /// <summary>Gets the number of rows in memory.</summary>
    internal int InMemory { get; }

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Dispose() => _changed.Dispose();

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public object?[]? Row(int index) => Loaded(index);

    /// <inheritdoc/>
    public object?[]? Loaded(int index) => index < InMemory ? Rows[index] : null;

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public IAsyncEnumerable<object?[]> ScanAsync(int from, int to, CancellationToken cancellationToken) => Rows[from..Math.Min(to, Rows.Length)].ToAsyncEnumerable();

    /// <summary>Shows other rows.</summary>
    /// <param name="rows">Rows.</param>
    internal void Replace(object?[][] rows)
    {
        Rows = rows;
        _changed.OnNext(IRowSource.Everything);
    }
}
