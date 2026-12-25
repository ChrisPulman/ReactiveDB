// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Guides;

/// <summary>A table that contains a searched value.</summary>
/// <param name="Table">Table or view.</param>
/// <param name="Rows">Number of rows with the value.</param>
/// <param name="Columns">Names of the columns with the value and the number of rows for each.</param>
/// <param name="Sql">Query that returns the rows.</param>
internal sealed record ValueMatch(TableModel Table, long Rows, IReadOnlyList<(string Name, long Rows)> Columns, string Sql)
{
    /// <summary>Gets the reason why the table could not be searched, or an empty string.</summary>
    internal string Problem { get; init; } = string.Empty;

    /// <inheritdoc/>
    public override string ToString() => $"{Table.Item.Name}, {(Problem.Length == 0 ? $"{Rows} rows" : Problem)}";
}
