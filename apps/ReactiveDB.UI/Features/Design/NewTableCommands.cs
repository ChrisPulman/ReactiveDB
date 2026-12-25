// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Input;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State.Design;

namespace ReactiveDB.UI.Features.Design;

/// <summary>Commands that create tables.</summary>
internal sealed class NewTableCommands
{
    /// <summary>Kind of pages that create a table.</summary>
    private const string Kind = "new-table";

    /// <summary>Places that offer new entries of a source.</summary>
    private const CommandPlaces Everywhere = CommandPlaces.NewMenu | CommandPlaces.SourceMenu | CommandPlaces.DatabaseMenu | CommandPlaces.SchemaMenu;

    /// <summary>Number of the latest page.</summary>
    private int _number;

    /// <summary>Registers the commands.</summary>
    /// <param name="shell">Application.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Register(AppShell shell) => shell.Commands.Register(
        new AppCommand("new-table", "New table…", CommandGroup.New, target => OpenAsync(target, null))
        {
            IsMain = true,
            Order = -1,
            Tip = "Choose the columns, keys and other parts of a new table",
            Gesture = new(Key.T, KeyModifiers.Control | KeyModifiers.Shift),
            NeedsSource = true,
            Accepts = DesignAccess.CanChange,
            Places = Everywhere,
            Roles = StartRoles.Design,
        },
        new AppCommand("new-table-query", "New table from a query…", CommandGroup.New, QueryTableForm.ShowAsync)
        {
            Tip = "Store the rows of a query in a new table",
            NeedsSource = true,
            Accepts = DesignAccess.CanChange,
            Places = CommandPlaces.SchemaMenu,
        },
        new AppCommand("new-table-like", "New table like this…", CommandGroup.Design, LikeAsync)
        {
            Tip = "Start with the columns, keys and indexes of this table",
            NeedsSource = true,
            Accepts = DesignAccess.CanChange,
            Applies = static target => target.Relation is not null,
            Requirement = "Select a table first.",
            Places = CommandPlaces.RelationMenu,
        });

    /// <summary>Reads a table and opens a page that starts with its definition.</summary>
    /// <param name="target">Selected table.</param>
    /// <returns>Completion of the work.</returns>
    private async Task LikeAsync(CommandTarget target)
    {
        var relation = target.Relation!;
        var (_, table) = await target.Shell.Work.RunAsync($"Reading {relation.Name}", token => target.Source.DescribeAsync(relation, token).AsTask());
        if (table is not null)
        {
            await OpenAsync(target, table);
        }
    }

    /// <summary>Opens a page for a new table.</summary>
    /// <param name="target">Selected source and entry.</param>
    /// <param name="template">Table whose definition is copied, or null.</param>
    /// <returns>Completion of the work.</returns>
    private async Task OpenAsync(CommandTarget target, TableModel? template)
    {
        var (shell, session) = (target.Shell, target.Source);
        var (_, place) = await shell.Work.RunAsync("Reading the schemas", token => DesignPlace.ReadAsync(session, target.Item, token));
        if (place is null)
        {
            return;
        }

        _number++;
        var key = $"{Kind}|{_number}";
        _ = shell.Pages.Open(key, () => NewTablePage.Create(shell, session, key, place, template), session);
    }
}
