// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Views.Tables;

/// <summary>A column in the list that arranges them.</summary>
/// <param name="index">Position in the table.</param>
/// <param name="name">Name.</param>
/// <param name="type">Type shown beside the name.</param>
/// <param name="isShown">Whether the grid shows it.</param>
internal sealed class ColumnState(int index, string name, string type, bool isShown)
{
    /// <summary>Gets the position in the table.</summary>
    internal int Index { get; } = index;

    /// <summary>Gets the name.</summary>
    internal string Name { get; } = name;

    /// <summary>Gets the type.</summary>
    internal string Type { get; } = type;

    /// <summary>Gets or sets a value indicating whether the grid shows the column.</summary>
    internal bool IsShown { get; set; } = isShown;
}
