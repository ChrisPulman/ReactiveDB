// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Hub;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;
using ReactiveDB.UI.Views.Sources;

namespace ReactiveDB.UI.Features.Sources;

/// <summary>Lets the user select tables of the open sources, whose names are read while the dialog is open.</summary>
internal static class CombineDialog
{
    /// <summary>Asks for the tables of the combined sources.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="title">Title.</param>
    /// <param name="action">Verb on the primary button.</param>
    /// <param name="selected">Tables that are selected already.</param>
    /// <param name="taken">Names that no selected table can have, because the combined source has tables of its own.</param>
    /// <returns>Selected tables, or null when the user cancels.</returns>
    internal static async Task<IReadOnlyList<HubChoice>?> AskAsync(AppShell shell, string title, string action, IReadOnlyList<HubChoice> selected, IReadOnlyCollection<string> taken)
    {
        using var closing = new CancellationTokenSource();
        var view = CombineView.Create(taken);
        foreach (var source in shell.Sources.Items)
        {
            if (!CanCombine(source))
            {
                continue;
            }

            var entry = new CombineEntry(source, null) { Remark = "reading the tables…" };
            view.AddSource(entry, selected);
            _ = LoadAsync(view, entry, closing.Token);
        }

        var accepted = await shell.Dialogs.ShowAsync(
            title,
            view,
            action,
            (_, _) => view.Validate() ? Task.CompletedTask : throw new InputException("Correct the selection."),
            new() { Start = view.Start, IsWide = true });
        await closing.CancelAsync();
        return accepted ? view.Choices : null;
    }

    /// <summary>Reports whether queries can read the tables of a source together with others.</summary>
    /// <param name="source">Source.</param>
    /// <returns>Whether it can be combined.</returns>
    internal static bool CanCombine(IDataSession source) => source is not (HubSession or LinkSession);

    /// <summary>Reads the tables of a source.</summary>
    /// <param name="view">Receives the tables.</param>
    /// <param name="source">Entry of the source.</param>
    /// <param name="cancellationToken">Stops reading.</param>
    /// <returns>Completion after the tables are listed.</returns>
    private static async Task LoadAsync(CombineView view, CombineEntry source, CancellationToken cancellationToken)
    {
        try
        {
            var tables = await Task.Run(() => ReadAsync(source.Source, cancellationToken), cancellationToken);
            source.Remark = $"{source.Source.Adapter}, {(tables.Count == 1 ? "1 table" : $"{tables.Count:N0} tables")}";
            view.AddTables(source, tables, "not found in the source");
        }
        catch (Exception error)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                // The dialog was closed before the tables were known.
                return;
            }

            source.Remark = ErrorText.For(error);
            view.AddTables(source, [], string.Empty);
        }
    }

    /// <summary>Lists the tables and views of a source without those of the system.</summary>
    /// <param name="source">Source.</param>
    /// <param name="cancellationToken">Stops reading.</param>
    /// <returns>Tables in the order of the explorer.</returns>
    private static async Task<List<CombineEntry>> ReadAsync(IDataSession source, CancellationToken cancellationToken)
    {
        var tables = new List<CombineEntry>();
        var scopes = new Queue<CatalogItem?>([null]);
        while (scopes.TryDequeue(out var scope))
        {
            await foreach (var item in source.BrowseAsync(scope, cancellationToken).ConfigureAwait(false))
            {
                if (item.IsRelation)
                {
                    tables.Add(new(source, item));
                }
                else if (item.Kind is CatalogKind.Schema or CatalogKind.Database && !(source is ProviderSession && item.IsReadOnly))
                {
                    scopes.Enqueue(item);
                }
            }
        }

        return tables;
    }
}
