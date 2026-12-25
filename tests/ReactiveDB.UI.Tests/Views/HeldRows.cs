// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Results;

namespace ReactiveDB.UI.Tests.Views;

/// <summary>Rows that are visible at once, while a test decides when they can be read for a copy or a search.</summary>
/// <param name="rows">Rows.</param>
/// <param name="wait">Gets the task that a read from a first row to the row after the last one waits for.</param>
internal sealed class HeldRows(IRowSource rows, Func<int, int, Task> wait) : IRowSource
{
    /// <inheritdoc/>
    public ColumnNames Columns => rows.Columns;

    /// <inheritdoc/>
    public int Count => rows.Count;

    /// <inheritdoc/>
    public IObservable<int>? Changed => rows.Changed;

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public object?[]? Row(int index) => rows.Row(index);

    /// <inheritdoc/>
    public async IAsyncEnumerable<object?[]> ScanAsync(int from, int to, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await wait(from, to).WaitAsync(cancellationToken);
        await foreach (var row in rows.ScanAsync(from, to, cancellationToken))
        {
            yield return row;
        }
    }
}
