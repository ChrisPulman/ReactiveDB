// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Tests.Data;

/// <summary>Creates requests and typed rows for storing checks.</summary>
internal static class StoreRows
{
    /// <summary>Creates a request without declared types.</summary>
    /// <param name="table">Table in the default schema.</param>
    /// <param name="mode">Treatment of the table.</param>
    /// <param name="columns">Comma-separated columns.</param>
    /// <param name="key">Comma-separated key columns, or an empty string.</param>
    /// <param name="conflict">Treatment of an existing key.</param>
    /// <returns>The request.</returns>
    internal static StoreRequest Request(string table, StoreMode mode, string columns, string key = "", KeyConflict conflict = KeyConflict.Stop) => new(
        new(CatalogKind.Table, table),
        mode,
        Array.ConvertAll(columns.Split(','), static name => new ColumnModel(name, string.Empty)),
        key.Split(',', StringSplitOptions.RemoveEmptyEntries),
        conflict);

    /// <summary>Creates typed rows from compact text.</summary>
    /// <param name="columns">Comma-separated columns.</param>
    /// <param name="rows">Rows separated by semicolons and values by vertical bars, or an empty string.</param>
    /// <param name="types">Type of each column.</param>
    /// <returns>The rows.</returns>
    internal static RowShape Shape(string columns, string rows, params Type[] types) =>
        new(columns.Split(','), types, Array.ConvertAll(rows.Split(';', StringSplitOptions.RemoveEmptyEntries), SessionReader.Row).ToAsyncEnumerable());

    /// <summary>Creates numbered rows that can end with an action.</summary>
    /// <param name="count">Number of rows.</param>
    /// <param name="end">Runs after the last row, or null.</param>
    /// <param name="cancellationToken">Stops the rows.</param>
    /// <returns>Rows with a number and a text.</returns>
    internal static async IAsyncEnumerable<object?[]> NumberedAsync(int count, Action? end = null, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        await Task.Yield();
        for (var index = 0; index < count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            yield return [index, $"row {index}"];
        }

        end?.Invoke();
    }
}
