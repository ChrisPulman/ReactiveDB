// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using ReactiveDB.UI.Data.Editing;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Tests.Features.Tables;

/// <summary>Allows changes of every table and stores none.</summary>
internal sealed class PlainEditor : IRowEditor
{
    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public TableModel Prepare(TableModel table) => table;

    /// <inheritdoc/>
    public ValueTask<ApplyOutcome> ApplyAsync(TableModel table, IReadOnlyList<RowChange> changes, CancellationToken cancellationToken) => throw new NotSupportedException();

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public string Preview(TableModel table, IReadOnlyList<RowChange> changes) => string.Empty;
}
