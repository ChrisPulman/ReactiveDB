// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Views;

/// <summary>Width of one column and what is known about its contents.</summary>
/// <param name="width">Expected width.</param>
internal sealed class GridColumn(double width)
{
    /// <summary>Gets or sets the width.</summary>
    internal double Width { get; set; } = width;

    /// <summary>Gets or sets the number of rows that were considered for the width. A width chosen by the user counts as enough rows.</summary>
    internal int Measured { get; set; }

    /// <summary>Gets or sets a value indicating whether the column is not shown.</summary>
    internal bool IsHidden { get; set; }

    /// <summary>Gets or sets the number of rows that the source had when the width was measured.</summary>
    internal int Rows { get; set; }

    /// <summary>Gets or sets the number of the last visible row that was considered for the width.</summary>
    internal int Seen { get; set; }
}
