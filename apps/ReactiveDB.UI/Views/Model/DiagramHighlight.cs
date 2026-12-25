// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Views.Model;

/// <summary>Tables of a diagram that stand out.</summary>
/// <param name="Selected">Selected table, or null.</param>
/// <param name="Found">Positions in the graph of the tables that a search found.</param>
/// <param name="Row">Row under a relation that is being drawn, or null.</param>
internal sealed record DiagramHighlight(DiagramBox? Selected, IReadOnlySet<int> Found, (DiagramBox Box, int Row)? Row = null)
{
    /// <summary>Gets a diagram without emphasis.</summary>
    internal static DiagramHighlight None { get; } = new(null, new HashSet<int>());

    /// <summary>Reports whether a line belongs to the selected table.</summary>
    /// <param name="line">Line.</param>
    /// <returns>Whether it stands out.</returns>
    internal bool Contains(DiagramLine line) => Selected is not null && (ReferenceEquals(line.From, Selected) || ReferenceEquals(line.To, Selected));
}
