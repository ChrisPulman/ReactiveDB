// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Native;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Editing;

/// <summary>Edits tables of the database of a session and of its attachments. Every database remembers its own changes.</summary>
/// <param name="databases">Databases of the session.</param>
/// <param name="dialect">Writes names and literals.</param>
internal sealed class AttachedRowEditor(NativeAttachments databases, ISqlDialect dialect) : IRowEditor
{
    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public TableModel Prepare(TableModel table) => Editor(databases.Store(table.Item.Database)).Prepare(table);

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<ApplyOutcome> ApplyAsync(TableModel table, IReadOnlyList<RowChange> changes, CancellationToken cancellationToken) =>
        Editor(databases.Writable(table.Item.Database)).ApplyAsync(table.WithoutDatabase(), changes, cancellationToken);

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public string Preview(TableModel table, IReadOnlyList<RowChange> changes) => Editor(databases.Store(table.Item.Database)).Preview(table, changes);

    /// <summary>Creates the editor of one database.</summary>
    /// <param name="store">Open database.</param>
    /// <returns>The editor.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private NativeRowEditor Editor(NativeStore store) => new(store.Undo, dialect);
}
