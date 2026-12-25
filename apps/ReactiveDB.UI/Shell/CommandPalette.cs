// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Shell;

/// <summary>Finds commands, tables, recent sources and open pages by name.</summary>
internal static class CommandPalette
{
    /// <summary>Largest number of tables read from one catalog.</summary>
    private const int SearchLimit = 50;

    /// <summary>Shows the palette and runs the choice.</summary>
    /// <param name="shell">Application.</param>
    /// <returns>Completion of the chosen action.</returns>
    internal static async Task ShowAsync(AppShell shell)
    {
        var entries = shell.Commands.Entries(shell.Target);
        foreach (var page in shell.Pages.Items)
        {
            var title = page.Title.Value;
            entries.Add(new(title.Text, title.Source.Length == 0 ? "Open page" : $"Open page, {title.Source}", Icons.Page, () => Show(shell, page)));
        }

        foreach (var node in shell.Explorer.Nodes)
        {
            if (node.Item is { IsRelation: true } relation)
            {
                entries.Add(Relation(shell, node.Session, relation));
            }
        }

        var chosen = await ChooseAsync(shell, "Search commands, tables and pages", entries, (text, token) => FindAsync(shell, text, token));
        if (chosen is not null)
        {
            await chosen.Run();
        }
    }

    /// <summary>Asks for one of several choices.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="placeholder">What can be found.</param>
    /// <param name="entries">Choices.</param>
    /// <param name="more">Finds more choices, or null.</param>
    /// <returns>The choice, or null when canceled.</returns>
    internal static async Task<PaletteEntry?> ChooseAsync(
        AppShell shell,
        string placeholder,
        IReadOnlyList<PaletteEntry> entries,
        Func<string, CancellationToken, Task<IReadOnlyList<PaletteEntry>>>? more = null)
    {
        PaletteEntry? chosen = null;
        using var view = PaletteView.Create(placeholder, entries, more, entry =>
        {
            chosen = entry;
            shell.Dialogs.Dismiss();
        });
        await shell.Dialogs.ShowPanelAsync(view, placeholder);
        return chosen;
    }

    /// <summary>Activates an open page.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="page">Page.</param>
    /// <returns>Completed work.</returns>
    private static Task Show(AppShell shell, IPage page)
    {
        shell.Pages.Activate(page);
        return Task.CompletedTask;
    }

    /// <summary>Offers a table or view.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="session">Source.</param>
    /// <param name="relation">Table or view.</param>
    /// <returns>The choice, which opens the relation.</returns>
    private static PaletteEntry Relation(AppShell shell, IDataSession session, CatalogItem relation)
    {
        var kind = relation.Kind is CatalogKind.View ? "View" : "Table";
        var place = relation.Schema is null ? session.Name : $"{relation.Schema}, {session.Name}";
        return new(relation.Name, $"{kind} in {place}", relation.Kind is CatalogKind.View ? Icons.View : Icons.Table, () => shell.OpenAsync(session, relation));
    }

    /// <summary>Searches the catalogs of the open sources.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="text">Typed text.</param>
    /// <param name="cancellationToken">Stops the search.</param>
    /// <returns>Matching tables and views.</returns>
    private static async Task<IReadOnlyList<PaletteEntry>> FindAsync(AppShell shell, string text, CancellationToken cancellationToken)
    {
        var entries = new List<PaletteEntry>();

        // Sources can open and close while a slow one is searched.
        foreach (var session in (IDataSession[])[.. shell.Sources.Items])
        {
            if (shell.Search?.Invoke(session) is not { } search)
            {
                continue;
            }

            foreach (var item in await FindAsync(search, text, cancellationToken))
            {
                if (item.IsRelation)
                {
                    entries.Add(Relation(shell, session, item));
                }
            }
        }

        return entries;
    }

    /// <summary>Searches the catalog of a source.</summary>
    /// <param name="search">Search of the source.</param>
    /// <param name="text">Typed text.</param>
    /// <param name="cancellationToken">Stops the search.</param>
    /// <returns>Matching entries. A source that was closed or does not answer has none, and must not hide those of the others.</returns>
    private static async Task<List<CatalogItem>> FindAsync(CatalogSearch search, string text, CancellationToken cancellationToken)
    {
        try
        {
            return await Task.Run(() => search(text, SearchLimit, cancellationToken).Take(SearchLimit).ToListAsync(cancellationToken).AsTask(), cancellationToken);
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            return [];
        }
    }
}
