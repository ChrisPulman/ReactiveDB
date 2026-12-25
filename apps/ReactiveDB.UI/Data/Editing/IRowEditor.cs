// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Editing;

/// <summary>Stores row changes in one transaction.</summary>
internal interface IRowEditor
{
    /// <summary>Prepares a table for reading and editing. The result can have a trailing column that identifies rows without a key and is not shown.</summary>
    /// <param name="table">Stored definition.</param>
    /// <returns>A definition with a row key, or with the reason why its rows cannot be edited.</returns>
    TableModel Prepare(TableModel table);

    /// <summary>Compares the original values with the stored rows, then applies every change or none.</summary>
    /// <param name="table">Table definition with a row key.</param>
    /// <param name="changes">Ordered changes.</param>
    /// <param name="cancellationToken">Rolls the transaction back.</param>
    /// <returns>The outcome.</returns>
    /// <exception cref="RowChangeException">A value or constraint was rejected.</exception>
    ValueTask<ApplyOutcome> ApplyAsync(TableModel table, IReadOnlyList<RowChange> changes, CancellationToken cancellationToken);

    /// <summary>Describes the statements that would store the changes, for review.</summary>
    /// <param name="table">Table definition with a row key.</param>
    /// <param name="changes">Ordered changes.</param>
    /// <returns>A readable script.</returns>
    string Preview(TableModel table, IReadOnlyList<RowChange> changes);
}
