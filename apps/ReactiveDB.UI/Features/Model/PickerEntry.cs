// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Features.Model;

/// <summary>A table that can be chosen for a diagram.</summary>
/// <param name="table">Position in the graph.</param>
/// <param name="name">Table name.</param>
/// <param name="detail">Schema and number of relations.</param>
/// <param name="isChecked">Whether the table is chosen.</param>
internal sealed class PickerEntry(int table, string name, string detail, bool isChecked)
{
    /// <summary>Gets the position in the graph.</summary>
    internal int Table { get; } = table;

    /// <summary>Gets the table name.</summary>
    internal string Name { get; } = name;

    /// <summary>Gets the schema and number of relations.</summary>
    internal string Detail { get; } = detail;

    /// <summary>Gets or sets a value indicating whether the table is chosen.</summary>
    internal bool IsChecked { get; set; } = isChecked;

    /// <summary>Returns the accessible name of the row.</summary>
    /// <returns>Name, detail and state.</returns>
    public override string ToString() => $"{Name}, {Detail}, {(IsChecked ? "chosen" : "not chosen")}";
}
