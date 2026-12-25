// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Shell;

/// <summary>A section of the start page.</summary>
/// <param name="Role">Commands offered in the section.</param>
/// <param name="Title">What somebody wants to do.</param>
/// <param name="Text">How to begin.</param>
internal sealed record StartGuide(StartRoles Role, string Title, string Text)
{
    /// <summary>Gets the sections in display order.</summary>
    internal static IReadOnlyList<StartGuide> All { get; } =
    [
        new(StartRoles.Look, "Look at data", "Open a source, then double-click a table on the left. The search box above the tables finds them by name."),
        new(StartRoles.Ask, "Ask a question", "Select a source, then choose tables, totals and conditions, or write SQL in an editor and run it with F5."),
        new(StartRoles.Design, "Design tables", "Create a database first, then add tables, keys and views to it."),
        new(StartRoles.Move, "Move data", "Import CSV, JSON, Parquet or Excel files as tables, and export the rows of any query."),
        new(StartRoles.Maintain, "Look after a database", "Back up a database while it is in use, and check a closed one for damage."),
    ];
}
