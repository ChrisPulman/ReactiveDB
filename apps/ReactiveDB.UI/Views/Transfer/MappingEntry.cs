// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Transfer;

namespace ReactiveDB.UI.Views.Transfer;

/// <summary>A row of the column list that the user can change.</summary>
/// <param name="column">First state.</param>
/// <param name="example">Value of the first row.</param>
internal sealed class MappingEntry(ImportColumn column, string example)
{
    /// <summary>Gets the name in the source.</summary>
    internal string Source { get; } = column.Source;

    /// <summary>Gets a value from the source.</summary>
    internal string Example { get; } = example;

    /// <summary>Gets or sets the current state.</summary>
    internal ImportColumn Column { get; set; } = column;

    /// <inheritdoc/>
    public override string ToString() => Source;
}
