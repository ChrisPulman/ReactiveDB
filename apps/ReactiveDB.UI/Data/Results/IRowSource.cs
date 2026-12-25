// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Results;

/// <summary>Rows shown by the grid, wherever they are kept. Members can be called while rows are still arriving.</summary>
internal interface IRowSource
{
    /// <summary>Value of <see cref="Changed"/> that tells that any row, or the columns, can differ.</summary>
    internal const int Everything = -1;

    /// <summary>Gets the column names.</summary>
    ColumnNames Columns { get; }

    /// <summary>Gets the number of rows known so far.</summary>
    int Count { get; }

    /// <summary>Gets a value indicating whether every row is kept by this application, so that reading all of them never asks a data source.</summary>
    bool IsLocal => false;

    /// <summary>Gets a value indicating whether rows can follow after the known ones, because the source has not counted them yet.</summary>
    bool HasMore => false;

    /// <summary>Gets a signal raised on any thread when missing rows arrive or values change, or null when rows only grow.</summary>
    /// <remarks>The number is the first affected row, or <see cref="Everything"/> when earlier rows were replaced.</remarks>
    IObservable<int>? Changed { get; }

    /// <summary>Gets a row without waiting. A missing row starts loading and is announced by <see cref="Changed"/>.</summary>
    /// <param name="index">Zero-based row below <see cref="Count"/>.</param>
    /// <returns>The values in column order, or null while they are loading.</returns>
    object?[]? Row(int index);

    /// <summary>Gets a row only when it is in memory. Sources that load rows on demand override this member so that a search starts no reads.</summary>
    /// <param name="index">Zero-based row below <see cref="Count"/>.</param>
    /// <returns>The values in column order, or null when they are not loaded.</returns>
    object?[]? Loaded(int index) => Row(index);

    /// <summary>Reads consecutive rows in order, waiting for those that are not loaded. Used by copy and export.</summary>
    /// <param name="from">First row.</param>
    /// <param name="to">Row after the last one.</param>
    /// <param name="cancellationToken">Stops reading.</param>
    /// <returns>The rows.</returns>
    IAsyncEnumerable<object?[]> ScanAsync(int from, int to, CancellationToken cancellationToken) => RowScan.ReadAsync(this, from, to, cancellationToken);
}
