// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Results;

namespace ReactiveDB.UI.Tests.Data.Guides;

/// <summary>Rows with three numbers that the application keeps itself, and the number of times that some of them were read.</summary>
internal sealed class CountedRows : IRowSource
{
    /// <summary>Initializes a new instance of the <see cref="CountedRows"/> class.</summary>
    /// <param name="columns">Column names.</param>
    /// <param name="count">Number of rows.</param>
    internal CountedRows(string[] columns, int count)
    {
        Columns.Set(columns);
        Count = count;
    }

    /// <inheritdoc/>
    public ColumnNames Columns { get; } = new();

    /// <inheritdoc/>
    public int Count { get; }

    /// <inheritdoc/>
    public bool IsLocal => true;

    /// <inheritdoc/>
    public IObservable<int>? Changed => null;

    /// <summary>Gets the number of reads, each of which decodes at least one page of a stored result.</summary>
    internal int Reads { get; private set; }

    /// <inheritdoc/>
    public object?[] Row(int index) => [index, (double)index / Count, 0D];

    /// <inheritdoc/>
    public async IAsyncEnumerable<object?[]> ScanAsync(int from, int to, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
    {
        Reads++;
        await Task.CompletedTask;
        for (var index = from; index < Math.Min(to, Count); index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            yield return Row(index);
        }
    }
}
