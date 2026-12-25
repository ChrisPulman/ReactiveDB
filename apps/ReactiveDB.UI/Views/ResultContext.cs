// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Results;

namespace ReactiveDB.UI.Views;

/// <summary>What another view of a result can use.</summary>
/// <param name="Session">Source of the rows, for further queries.</param>
/// <param name="Sql">Statement that returned the rows.</param>
/// <param name="Rows">Received rows. They stay valid until the view is removed.</param>
/// <param name="Columns">Column names.</param>
internal sealed record ResultContext(IDataSession Session, string Sql, IRowSource Rows, ColumnNames Columns)
{
    /// <summary>Gets a value indicating whether the source has more rows than were received.</summary>
    internal bool IsTruncated { get; init; }

    /// <summary>Gets the values of the parameters of the statement, or null.</summary>
    internal IReadOnlyDictionary<string, object?>? Parameters { get; init; }
}
