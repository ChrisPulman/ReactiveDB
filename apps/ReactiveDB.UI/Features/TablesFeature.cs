// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Shell;

namespace ReactiveDB.UI.Features;

/// <summary>Opens the page of a table, whose sections come from other features.</summary>
internal static class TablesFeature
{
    /// <summary>Page kind of a table.</summary>
    internal const string Kind = "table";

    /// <summary>Page kind of a source.</summary>
    internal const string SourceKind = "source";

    /// <summary>Position before the commands that open an editor.</summary>
    private const int First = -10;

    /// <summary>Registers the commands.</summary>
    /// <param name="shell">Application.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static void Register(AppShell shell) => shell.Commands.Register(
        new AppCommand("open-table", "Open", CommandGroup.Open, static target => target.Shell.OpenTable(target.Source, target.Relation!))
        {
            Tip = "Show the rows, structure and values of this table",
            NeedsSource = true,
            Order = First,
            Applies = static target => target.Relation is not null && target.Shell.TableSections.Exists(section => section.Applies(target)),
            Requirement = "Select a table or view first.",
            Places = CommandPlaces.RelationMenu | CommandPlaces.Activate,
        },
        new AppCommand("open-source", "Overview", CommandGroup.Open, static target => target.Shell.OpenSource(target.Source)?.GoFirst())
        {
            Tip = "Show the size, health and activity of this source",
            NeedsSource = true,
            Order = First,
            Applies = static target => target.Session is not null && target.Shell.SourceSections.Exists(section => section.Applies(target with { Item = null })),
            Places = CommandPlaces.SourceMenu,
        });
}
