// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Shell;

/// <summary>Names of command groups.</summary>
internal static class CommandGroups
{
    /// <summary>Selects the heading of a group.</summary>
    /// <param name="group">Group.</param>
    /// <returns>Display text.</returns>
    internal static string Name(CommandGroup group) => group switch
    {
        CommandGroup.Open => "Open",
        CommandGroup.New => "New",
        CommandGroup.Sources => "Data sources",
        CommandGroup.Query => "Queries",
        CommandGroup.Rows => "Rows",
        CommandGroup.Analyze => "Analysis",
        CommandGroup.Design => "Design",
        CommandGroup.Transfer => "Import and export",
        CommandGroup.Maintain => "Maintenance",
        CommandGroup.Names => "Names",
        CommandGroup.Pages => "Pages",
        CommandGroup.View => "Window",
        CommandGroup.Help => "Settings and help",
        _ => "Close",
    };
}
