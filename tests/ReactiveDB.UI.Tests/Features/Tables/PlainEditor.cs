// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using ReactiveDB.UI.Data.Editing;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Tests.Features.Tables;

/// <summary>Allows changes of every table and remembers what it had to store.</summary>
internal sealed class PlainEditor : IRowEditor
{
    /// <summary>Gets the changes that were stored.</summary>
    internal List<RowChange> Stored { get; } = [];

    /// <summary>Gets or sets the task that every transaction waits for.</summary>
    internal Task Wait { get; set; } = Task.CompletedTask;

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public TableModel Prepare(TableModel table) => table;

    /// <inheritdoc/>
    public async ValueTask<ApplyOutcome> ApplyAsync(TableModel table, IReadOnlyList<RowChange> changes, CancellationToken cancellationToken)
    {
        await Wait.WaitAsync(cancellationToken);
        Stored.AddRange(changes);
        return new(changes.Count, []);
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public string Preview(TableModel table, IReadOnlyList<RowChange> changes) => string.Empty;
}
