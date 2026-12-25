// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Threading;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Hub;
using ReactiveDB.UI.Data.Native;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;
using ReactiveUI.Primitives;

namespace ReactiveDB.UI.Features.Sources;

/// <summary>Combines tables of several sources, so that one query can use all of them.</summary>
/// <param name="shell">Application.</param>
internal sealed class CombineCommands(AppShell shell)
{
    /// <summary>Position after the commands that connect to servers.</summary>
    private const int OpenOrder = 3;

    /// <summary>Command that changes the selection.</summary>
    private const string ChangeCommand = "change-combined";

    /// <summary>Number of the latest combined source.</summary>
    private int _count;

    /// <summary>Registers the commands and the section that lists the tables.</summary>
    internal void Register()
    {
        shell.Sources.Leaving.Add(session => ReleaseAsync(table => ReferenceEquals(table.Source, session)));
        shell.SourceSections.Add(new(
            "combined",
            "Combined tables",
            0,
            static target => target.Session is HubSession,
            static context => CombinedSection.Create((HubSession)context.Session, context.Shell, ChangeCommand)));
        shell.Commands.Register(
            new AppCommand("combine-sources", "Combine sources…", CommandGroup.Sources, _ => CombineAsync())
            {
                Order = OpenOrder,
                Tip = "Use tables of several open databases, files and servers in the same query",
                Applies = static target => HasSources(target.Shell),
                Requirement = "Open a database, file or server first.",
                Places = CommandPlaces.OpenMenu,
            },
            new AppCommand(ChangeCommand, "Choose the combined tables…", CommandGroup.Sources, target => ChangeAsync((HubSession)target.Source))
            {
                Tip = "Add, remove and rename the tables that queries can use here",
                NeedsSource = true,
                Accepts = static session => session is HubSession,
                Places = CommandPlaces.SourceMenu,
            },
            new AppCommand("load-combined", "Load into memory…", CommandGroup.Sources, target => LoadAsync((HubSession)target.Source, FindRemote(target)!))
            {
                Tip = "Copy the rows into memory, so that repeated queries do not read the source again",
                NeedsSource = true,
                Accepts = static session => session is HubSession,
                Applies = static target => FindRemote(target) is { Attachment: null },
                Requirement = "Select a combined table whose rows are read from another source.",
                Places = CommandPlaces.RelationMenu,
            },
            new AppCommand("unload-combined", "Read from the source again", CommandGroup.Sources, target => UnloadAsync((HubSession)target.Source, target.Relation!.Name))
            {
                Tip = "Discard the copy in memory. Queries then read the current rows of the source",
                NeedsSource = true,
                Accepts = static session => session is HubSession,
                Applies = static target => target is { Session: HubSession hub, Relation.Name: var name } && FindLoaded(hub, name) is not null,
                Requirement = "Select a combined table that was loaded into memory.",
                Places = CommandPlaces.RelationMenu,
            });
    }

    /// <summary>Removes the tables of a database that is about to close from every combined source.</summary>
    /// <param name="store">Database.</param>
    /// <returns>Completion after no combined source uses it.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal Task ReleaseAsync(NativeStore store) => ReleaseAsync(table => table.Source is NativeSession session
        && session.Attachments.Items.GetValueOrDefault(table.Origin.Item.Database ?? string.Empty) is { } attachment
        && ReferenceEquals(attachment.Store, store));

    /// <summary>Finds the combined table of a command when its rows are read from another source.</summary>
    /// <param name="target">What the command acts on.</param>
    /// <returns>The table, or null.</returns>
    private static HubTable? FindRemote(CommandTarget target) => target is { Session: HubSession hub, Relation: { } relation } ? hub.Find(relation.Name) : null;

    /// <summary>Finds a combined table that was loaded into memory.</summary>
    /// <param name="hub">Combined sources.</param>
    /// <param name="name">Name in queries.</param>
    /// <returns>The table, or null.</returns>
    private static HubTable? FindLoaded(HubSession hub, string name)
    {
        foreach (var table in hub.Tables)
        {
            if (table.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                return hub.IsLoaded(table) ? table : null;
            }
        }

        return null;
    }

    /// <summary>Reports whether a source with tables is open.</summary>
    /// <param name="shell">Application.</param>
    /// <returns>Whether tables can be combined.</returns>
    private static bool HasSources(AppShell shell)
    {
        foreach (var source in shell.Sources.Items)
        {
            if (CombineDialog.CanCombine(source))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Describes the rows that a script has read.</summary>
    /// <param name="tables">Tables that it used.</param>
    /// <returns>One sentence.</returns>
    private static string Describe(IReadOnlyList<HubTable> tables)
    {
        var parts = new List<string>(tables.Count);
        foreach (var table in tables)
        {
            parts.Add($"{StatusText.Rows(table.LatestRows)} of {table.Name} from {table.Source.Name}");
        }

        return $"Read {string.Join(", ", parts)}.";
    }

    /// <summary>Tells which tables left with their source.</summary>
    /// <param name="hub">Combined sources.</param>
    /// <param name="tables">Tables of the closed source.</param>
    /// <returns>The sentences.</returns>
    private static string DescribeRelease(HubSession hub, IReadOnlyList<HubTable> tables)
    {
        var lost = new List<string>();
        var copies = new List<string>();
        foreach (var table in tables)
        {
            (hub.IsLoaded(table) ? copies : lost).Add(table.Name);
        }

        var first = lost.Count == 0 ? string.Empty : $"{hub.Name} no longer contains {string.Join(", ", lost)}, because its source was closed or detached. ";
        var second = copies.Count == 0 ? string.Empty : $"{hub.Name} keeps the {(copies.Count == 1 ? "copy" : "copies")} of {string.Join(", ", copies)} in memory.";
        return (first + second).TrimEnd();
    }

    /// <summary>Shows the rows that a script has read.</summary>
    /// <param name="state">Status of the application and the tables.</param>
    private static void ReportReads(object state)
    {
        var (work, tables) = ((WorkTracker Work, IReadOnlyList<HubTable> Tables))state;
        work.Report(Describe(tables));
    }

    /// <summary>Reports whether a selection still has a table under its name.</summary>
    /// <param name="choices">Selection.</param>
    /// <param name="table">Table.</param>
    /// <returns>Whether the table stays.</returns>
    private static bool Contains(IReadOnlyList<HubChoice> choices, HubTable table)
    {
        var same = new HubChoice(table.Source, table.Origin.Item, table.Name);
        foreach (var choice in choices)
        {
            if (choice.IsSameTable(same) && choice.Name == table.Name)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Asks for tables and opens them as a new source.</summary>
    /// <returns>Completion after the source is shown.</returns>
    private async Task CombineAsync()
    {
        if (await CombineDialog.AskAsync(shell, "Combine sources", "Combine", [], []) is not { } choices)
        {
            return;
        }

        _count++;
        var hub = new HubSession($"combined {_count}");
        if (!await SelectAsync(hub, choices))
        {
            await hub.DisposeAsync();
            return;
        }

        _ = hub.Reads.Subscribe(tables => Dispatcher.UIThread.Post(static state => ReportReads(state!), (shell.Work, tables)));
        await shell.Sources.AddAsync(hub, null);
        shell.Work.Report($"Combined {(choices.Count == 1 ? "1 table" : $"{choices.Count:N0} tables")}. Use their names in one query.");
    }

    /// <summary>Changes the tables of a combined source.</summary>
    /// <param name="hub">Combined sources.</param>
    /// <returns>Completion after the explorer shows the tables.</returns>
    private async Task ChangeAsync(HubSession hub)
    {
        var selected = new List<HubChoice>(hub.Tables.Count);
        foreach (var table in hub.Tables)
        {
            selected.Add(new(table.Source, table.Origin.Item, table.Name));
        }

        if (await CombineDialog.AskAsync(shell, $"Choose the tables of {hub.Name}", "Apply", selected, hub.OwnTables) is not { } choices)
        {
            return;
        }

        var lost = new List<string>();
        foreach (var table in hub.Tables)
        {
            if (hub.IsLoaded(table) && !Contains(choices, table))
            {
                lost.Add(table.Name);
            }
        }

        var names = string.Join(", ", lost);
        if (lost.Count != 0 && !await shell.Dialogs.ConfirmAsync($"Discard {names}?", $"The copy of {names} in memory is lost. The source keeps its rows.", $"Discard {names}", true))
        {
            return;
        }

        if (!await SelectAsync(hub, choices))
        {
            return;
        }

        await shell.RefreshAsync(hub);
        shell.Work.Report($"{hub.Name} contains {(choices.Count == 1 ? "1 table" : $"{choices.Count:N0} tables")}.");
    }

    /// <summary>Reads the definitions of tables and makes them available to queries.</summary>
    /// <param name="hub">Combined sources.</param>
    /// <param name="choices">Selection.</param>
    /// <returns>Whether all of them can be used.</returns>
    private async Task<bool> SelectAsync(HubSession hub, IReadOnlyList<HubChoice> choices)
    {
        var (succeeded, _) = await shell.Work.RunAsync("Reading the selected tables", async token =>
        {
            await hub.SelectAsync(choices, token).ConfigureAwait(false);
            return true;
        });
        return succeeded;
    }

    /// <summary>Copies a table into memory after comparing its size with the available memory.</summary>
    /// <param name="hub">Combined sources.</param>
    /// <param name="table">Table.</param>
    /// <returns>Completion after the copy.</returns>
    private async Task LoadAsync(HubSession hub, HubTable table)
    {
        var inputs = shell.Inputs;
        var (measured, size) = await shell.Work.RunAsync($"Measuring {table.Name}", token => HubSize.MeasureAsync(table, token));
        if (!measured)
        {
            return;
        }

        var text = $"{table.Name} has {StatusText.Rows(size!.Rows)} and needs about {StatusText.Size(size.Bytes)} of memory."
            + (size.Available == 0 ? string.Empty : $" This computer has {StatusText.Size(size.Available)} of free memory.")
            + (size.IsRisky ? " The computer can become slow or run out of memory. Use a WHERE condition in your queries instead." : string.Empty)
            + " Later changes in the source do not appear in the copy.";
        if (!await shell.Dialogs.ConfirmAsync($"Load {table.Name} into memory?", text, size.IsRisky ? "Load anyway" : "Load into memory", size.IsRisky, isLate: shell.Interrupts(inputs)))
        {
            return;
        }

        var (loaded, rows) = await shell.Work.RunAsync(new($"Loading {table.Name}"), (progress, token) => hub.LoadAsync(table, new RowProgress(progress, size.Rows), token));
        if (!loaded)
        {
            return;
        }

        await shell.RefreshAsync(hub);
        shell.Work.Report($"Loaded {StatusText.Rows(rows)} of {table.Name} into memory.");
    }

    /// <summary>Discards the copy of a table.</summary>
    /// <param name="hub">Combined sources.</param>
    /// <param name="name">Name in queries.</param>
    /// <returns>Completion after the explorer shows the table of the source.</returns>
    private async Task UnloadAsync(HubSession hub, string name)
    {
        var table = FindLoaded(hub, name)!;
        var (succeeded, _) = await shell.Work.RunAsync($"Discarding the copy of {name}", async token =>
        {
            await hub.UnloadAsync(table, token).ConfigureAwait(false);
            return true;
        });
        if (!succeeded)
        {
            return;
        }

        await shell.RefreshAsync(hub);
        shell.Work.Report($"Queries read {name} from {table.Source.Name} again.");
    }

    /// <summary>Removes tables from every combined source.</summary>
    /// <param name="isGone">Selects the tables.</param>
    /// <returns>Completion after the explorer shows the remaining tables.</returns>
    private async Task ReleaseAsync(Predicate<HubTable> isGone)
    {
        foreach (var source in (IDataSession[])[.. shell.Sources.Items])
        {
            if (source is not HubSession hub)
            {
                continue;
            }

            if (await hub.ReleaseAsync(isGone) is not { Count: > 0 } tables)
            {
                continue;
            }

            await shell.RefreshAsync(hub);
            shell.Work.Report(DescribeRelease(hub, tables));
        }
    }
}
