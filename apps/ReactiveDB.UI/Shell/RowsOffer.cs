// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Results;

namespace ReactiveDB.UI.Shell;

/// <summary>Rows that a page shows, so that other features can export, copy, compare or analyze them.</summary>
/// <param name="Name">Short name for files and new tables, such as the table name.</param>
/// <param name="Session">Source of the rows.</param>
/// <param name="Relation">Table or view when the rows come from one, or null for a query.</param>
/// <param name="Sql">Query that returns all rows, without a row limit.</param>
/// <param name="Rows">Received rows, or null when the query must run.</param>
internal sealed record RowsOffer(string Name, IDataSession Session, CatalogItem? Relation, string Sql, IRowSource? Rows)
{
    /// <summary>Gets a value indicating whether the received rows are all rows of the query, so that it does not have to run again.</summary>
    internal bool IsComplete { get; init; }

    /// <summary>Gets the parameters of the query, or null.</summary>
    internal IReadOnlyDictionary<string, object?>? Parameters { get; init; }
}
