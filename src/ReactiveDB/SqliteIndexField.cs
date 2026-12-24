// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Describes an indexed column or a computed secondary key.</summary>
/// <param name="Column">Source column when the term is a direct reference.</param>
/// <param name="Evaluate">Bound evaluator for computed terms.</param>
[System.Diagnostics.DebuggerDisplay("{Column}")]
internal readonly record struct SqliteIndexField(SqliteColumnInfo? Column, Func<SqliteLogicalRow, object?>? Evaluate)
{
    /// <summary>Gets the default collation before an explicit override.</summary>
    internal string Collation => Column?.Collation ?? "BINARY";

    /// <summary>Gets the storage key position. Expressions never replace a primary locator.</summary>
    internal int PrimaryKeyOrdinal => Column?.PrimaryKeyOrdinal ?? 0;

    /// <summary>Obtains the logical value used to validate the stored secondary key.</summary>
    /// <param name="row">Physical source record.</param>
    /// <param name="values">Projected named fields.</param>
    /// <returns>The computed or projected key component.</returns>
    internal object? Read(SqliteLogicalRow row, Dictionary<string, object?> values) =>
        Column is null ? Evaluate!(row) : values[Column.Name];
}
