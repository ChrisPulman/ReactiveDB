// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using ReactiveDB.UI.Data.Editing;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Hub;

/// <summary>Edits the tables in memory. The tables of other sources are only read.</summary>
/// <param name="hub">Combined sources.</param>
/// <param name="inner">Editor of the engine.</param>
internal sealed class HubRowEditor(HubSession hub, IRowEditor inner) : IRowEditor
{
    /// <inheritdoc/>
    public TableModel Prepare(TableModel table) => hub.Find(table.Item.Name) is null ? inner.Prepare(table) : table;

    /// <inheritdoc/>
    public ValueTask<ApplyOutcome> ApplyAsync(TableModel table, IReadOnlyList<RowChange> changes, CancellationToken cancellationToken) => hub.Find(table.Item.Name) is { } source
        ? throw new InvalidOperationException($"Change the rows of {table.Item.Name} in {source.Source.Name}.")
        : inner.ApplyAsync(table, changes, cancellationToken);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public string Preview(TableModel table, IReadOnlyList<RowChange> changes) => inner.Preview(table, changes);
}
