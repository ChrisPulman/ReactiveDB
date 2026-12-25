// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Shell;

/// <summary>A row of a column list.</summary>
/// <param name="name">Column name.</param>
/// <param name="detail">Column type.</param>
/// <param name="isChecked">Whether the column starts selected.</param>
internal sealed class ColumnEntry(string name, string detail, bool isChecked)
{
    /// <summary>Gets the column name.</summary>
    internal string Name { get; } = name;

    /// <summary>Gets the column type.</summary>
    internal string Detail { get; } = detail;

    /// <summary>Gets or sets a value indicating whether the column is selected.</summary>
    internal bool IsChecked { get; set; } = isChecked;

    /// <summary>Returns the accessible name of the row.</summary>
    /// <returns>Name, type and state.</returns>
    public override string ToString() => $"{Name}, {(Detail.Length == 0 ? string.Empty : $"{Detail}, ")}{(IsChecked ? "selected" : "not selected")}";
}
