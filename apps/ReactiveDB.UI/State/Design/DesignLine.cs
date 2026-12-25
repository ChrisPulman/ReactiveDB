// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.State.Design;

/// <summary>One line of the table designer. Lines name a place and not a value, so that they stay valid while the definition changes.</summary>
/// <param name="Part">Kind of part.</param>
/// <param name="Index">Position within the part, or -1 for the heading.</param>
internal sealed record DesignLine(DesignPart Part, int Index = -1)
{
    /// <summary>Gets a value indicating whether the line is the heading of its part.</summary>
    internal bool IsHeading => Index < 0;

    /// <summary>Counts the lines below the heading of a part.</summary>
    /// <param name="design">Design.</param>
    /// <param name="part">Kind of part.</param>
    /// <returns>Number of items.</returns>
    internal static int Count(TableDesign design, DesignPart part) => part switch
    {
        DesignPart.Columns => design.Current.Columns.Count,
        DesignPart.Keys => design.Current.Keys.Count,
        DesignPart.References => design.Current.ForeignKeys.Count,
        DesignPart.Checks => design.Current.Checks.Count,
        DesignPart.Indexes => design.Current.Indexes.Count,
        DesignPart.Triggers => design.Current.Triggers.Count,
        DesignPart.ReferencedBy => design.Stored?.ReferencedBy.Count ?? 0,
        _ => 0,
    };
}
