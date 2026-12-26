// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Stored;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State.Code;
using ReactiveDB.UI.Views;
using ReactiveUI.Primitives;

namespace ReactiveDB.UI.Features.Queries;

/// <summary>Stores queries with a name and runs them again.</summary>
/// <param name="shell">Application.</param>
/// <param name="pages">Opens editors.</param>
/// <param name="list">The queries, ordered by folder and name.</param>
internal sealed class SavedQueries(AppShell shell, QueryPages pages, StoredList<SavedQuery> list)
{
    /// <summary>Title of the list and of the section of the start page.</summary>
    private const string Heading = "Saved queries";

    /// <summary>Queries in the menu of a source and on the start page. The dialog lists all of them.</summary>
    private const int MenuCount = 10;

    /// <summary>Field of the name.</summary>
    private const string Name = "name";

    /// <summary>Field of the folder.</summary>
    private const string Folder = "folder";

    /// <summary>Field of the parameter values.</summary>
    private const string Values = "values";

    /// <summary>Asks for a name and stores the text of an editor.</summary>
    /// <param name="page">Editor.</param>
    /// <returns>Completion of the dialog.</returns>
    internal async Task SaveAsync(QueryPage page)
    {
        var version = page.Version;
        var parameters = await ReadParametersAsync(page);
        var stored = page.Stored;
        var query = new SavedQuery(stored?.Name ?? string.Empty, stored?.Folder ?? string.Empty, page.Sql, page.Session.Location, page.Session.Name) { Parameters = parameters };
        if (await AskAsync($"Save {page.Title.Value.Text} as a named query", "Save query", query, null) is not { } named)
        {
            return;
        }

        if (!page.IsClosed)
        {
            page.Stored = named;
            page.File = null;
            page.Title.Value = page.Title.Value with { Text = named.Name };
            page.MarkSaved(version);
        }

        shell.Work.Report($"Saved the query {named.Path}.");
    }

    /// <summary>Replaces a stored query.</summary>
    /// <param name="old">Stored query.</param>
    /// <param name="query">New content.</param>
    /// <returns>The new query.</returns>
    internal async Task<SavedQuery> ChangeAsync(SavedQuery? old, SavedQuery query)
    {
        await list.UpdateAsync(queries =>
        {
            var changed = new List<SavedQuery>(queries.Count + 1) { query };
            foreach (var other in queries)
            {
                if (!other.IsSame(query) && old?.IsSame(other) is not true)
                {
                    changed.Add(other);
                }
            }

            changed.Sort(static (left, right) => string.Compare(left.Path, right.Path, StringComparison.OrdinalIgnoreCase));
            return changed;
        });
        return query;
    }

    /// <summary>Runs a query in its editor.</summary>
    /// <param name="query">Stored query.</param>
    /// <param name="session">Source, or null for the one that it was written for.</param>
    /// <returns>Completion of the start.</returns>
    internal async Task RunAsync(SavedQuery query, IDataSession? session)
    {
        if (await OpenAsync(query, session) is { } page)
        {
            page.Query.RunAll();
        }
    }

    /// <summary>Lists choices that run a query, for the palette and the menu of a source.</summary>
    /// <param name="place">Menu, or none for the palette.</param>
    /// <param name="target">Source.</param>
    /// <returns>The choices.</returns>
    internal IReadOnlyList<PaletteEntry> Entries(CommandPlaces place, CommandTarget target)
    {
        var entries = new List<PaletteEntry>();
        foreach (var query in list.Items)
        {
            if (place is CommandPlaces.None)
            {
                entries.Add(new($"Run {query.Path}", query.Source, Icons.Run, () => RunAsync(query, null)));
            }
            else if (entries.Count < MenuCount && target.Session is { } session && ScriptSource.Is(session, query.Location, query.Source))
            {
                entries.Add(new($"Run {query.Path}", CodeSample.Line(query.Sql), Icons.Run, () => RunAsync(query, session)));
            }
        }

        return entries;
    }

    /// <summary>Shows the queries and runs the selected one.</summary>
    /// <returns>Completion of the dialog.</returns>
    internal async Task ShowAsync()
    {
        using var view = SearchView<SavedQuery>.Create(
            new("Search saved queries", "Name, folder or SQL", Heading, "query", "No query was found. Open an editor and select \"Save as a named query…\" to store one."),
            static query => query.Path.ToUpperInvariant(),
            Rate,
            static query => SearchRow.Create(query.Name, query.Folder),
            Explain);
        Fill();
        var edit = Build.Action("Open", "Open the selected query in an editor without running it", () =>
        {
            if (view.Selected is { } query)
            {
                shell.Dialogs.Dismiss();
                _ = OpenAsync(query, null);
            }
        });
        var rename = Build.Action("Rename…", "Change the name or folder of the selected query", () => _ = RenameAsync(view.Selected, Follow));
        var delete = Build.Action("Delete…", "Delete the selected query", () => _ = DeleteAsync(view.Selected, view.Leave));
        using var changes = list.Changed.Subscribe(_ => Dispatcher.UIThread.Post(Fill));
        var isRun = await shell.Dialogs.ShowAsync(
            Heading,
            view,
            "Run",
            static (_, _) => Task.CompletedTask,
            new() { IsWide = true, Start = view.FocusSearch, Ready = view.IsSelected, Extra = [edit, rename, delete] });
        if (isRun && view.Selected is { } selected)
        {
            await RunAsync(selected, null);
        }

        void Fill() => view.Show(list.Items);

        void Follow(SavedQuery earlier, SavedQuery renamed) => view.Follow(list.Items, earlier, renamed);
    }

    /// <summary>Creates the section of the start page, which is hidden while nothing is stored.</summary>
    /// <returns>The section.</returns>
    internal Control CreateSection()
    {
        var actions = new WrapPanel { ItemSpacing = Build.Gap, LineSpacing = Build.Gap };
        var title = Build.Label(Heading);
        title.FontWeight = FontWeight.SemiBold;
        AutomationProperties.SetHeadingLevel(title, Build.SectionLevel);
        var section = new StackPanel { Spacing = Build.Gap };
        section.Children.AddRange([title, actions]);
        var buttons = Rebuilder.Create(actions);
        IDisposable? changes = null;
        section.AttachedToVisualTree += (_, _) =>
        {
            changes = list.Changed.Subscribe(_ => Dispatcher.UIThread.Post(Fill));
            Fill();
        };
        section.DetachedFromVisualTree += (_, _) => changes?.Dispose();
        Fill();
        return section;

        void Fill() => buttons.Run(Create);

        void Create()
        {
            var queries = list.Items;
            section.IsVisible = queries.Count != 0;
            actions.Children.Clear();
            for (var index = 0; index < Math.Min(queries.Count, MenuCount); index++)
            {
                var query = queries[index];
                var run = Build.Action(Build.Shown(query.Path), $"Run this query on {query.Source}", () => _ = RunAsync(query, null));
                AutomationProperties.SetName(run, $"Run {query.Path} on {query.Source}");
                actions.Children.Add(run);
            }

            actions.Children.Add(Build.Action("All saved queries…", "Search, open, rename and delete saved queries", () => _ = ShowAsync()));
        }
    }

    /// <summary>Rates how a query matches a search.</summary>
    /// <param name="query">Query.</param>
    /// <param name="text">Searched text.</param>
    /// <returns>0 for the name, 1 for the folder, 2 for the text and 4 for no match.</returns>
    private static int Rate(SavedQuery query, string text)
    {
        if (query.Name.Contains(text, StringComparison.OrdinalIgnoreCase))
        {
            return 0;
        }

        if (query.Folder.Contains(text, StringComparison.OrdinalIgnoreCase))
        {
            return 1;
        }

        return query.Sql.Contains(text, StringComparison.OrdinalIgnoreCase) ? 1 + 1 : SearchView<SavedQuery>.NoMatch;
    }

    /// <summary>Explains a query.</summary>
    /// <param name="query">Query.</param>
    /// <returns>The texts.</returns>
    private static List<Control> Explain(SavedQuery query)
    {
        var title = Build.Label(query.Path);
        title.FontWeight = FontWeight.SemiBold;
        List<Control> details = [title, Build.Text($"Written for {query.Source}", Palette.Muted)];
        foreach (var parameter in query.Parameters)
        {
            details.Add(Build.Text(parameter.Text.Length == 0 ? parameter.Label : $"{parameter.Label} = {parameter.Text}", Palette.Muted));
        }

        details.Add(CodeSample.Create(query.Sql));
        return details;
    }

    /// <summary>Opens a query in its editor.</summary>
    /// <param name="query">Stored query.</param>
    /// <param name="session">Source, or null for the one that it was written for.</param>
    /// <returns>The page, or null when no source is open.</returns>
    private async Task<QueryPage?> OpenAsync(SavedQuery query, IDataSession? session)
    {
        var source = session ?? await FindSourceAsync(query);
        if (source is null)
        {
            shell.Work.Report($"Open {query.Source} or another source first to use {query.Path}.");
            return null;
        }

        foreach (var parameter in query.Parameters)
        {
            pages.Parameters.Suggest(source, parameter);
        }

        var page = pages.OpenStored(source, query.Name, query.Sql, editor => editor.Stored?.IsSame(query) is true);
        page.Stored ??= query;
        return page;
    }

    /// <summary>Finds the source of a query, and opens its file when it is closed.</summary>
    /// <param name="query">Stored query.</param>
    /// <returns>The source, or null.</returns>
    private async Task<IDataSession?> FindSourceAsync(SavedQuery query)
    {
        if (ScriptSource.Find(shell.Sources, query.Location, query.Source) is { } open)
        {
            return open;
        }

        if (await Task.Run(() => Path.IsPathFullyQualified(query.Location) && Path.Exists(query.Location)))
        {
            return await shell.Sources.OpenPathAsync(query.Location);
        }

        return shell.Target.Session ?? (shell.Sources.Items.Count == 0 ? null : await SourcePicker.ChooseAsync(shell, $"Run {query.Path}", shell.Sources.Items));
    }

    /// <summary>Reads the parameters of an editor with their last values.</summary>
    /// <param name="page">Editor.</param>
    /// <returns>The parameters.</returns>
    private async Task<IReadOnlyList<SavedParameter>> ReadParametersAsync(QueryPage page)
    {
        var (syntax, sql) = (page.Query.Editor.Syntax, page.Sql);
        var parameters = await Task.Run(() => CodeParameters.Read(syntax, sql, new HashSet<string>()));
        return parameters.Items.ConvertAll(parameter =>
        {
            var input = pages.Parameters[page.Session, parameter.Label];
            return new SavedParameter(parameter.Label, input.Text, input.Type.ToString());
        });
    }

    /// <summary>Asks for the name and folder of a query and stores it.</summary>
    /// <param name="title">Dialog title.</param>
    /// <param name="action">Verb of the button.</param>
    /// <param name="query">Query.</param>
    /// <param name="old">Stored query that is replaced, or null.</param>
    /// <returns>The stored query, or null when the user canceled.</returns>
    private async Task<SavedQuery?> AskAsync(string title, string action, SavedQuery query, SavedQuery? old)
    {
        List<FormField> fields =
        [
            FormField.Text(Name, "Name", query.Name) with { IsRequired = true, Placeholder = "Monthly revenue" },
            FormField.EditableChoice(Folder, "Folder", Folders()) with { Default = query.Folder, Placeholder = "None" },
        ];
        var asksForValues = query.Parameters.Count != 0 && old is null;
        if (asksForValues)
        {
            fields.Add(FormField.Check(Values, "Keep the last values of its parameters", true));
        }

        var values = await FormDialog.ShowAsync(shell, new(title, action, fields));
        if (values is null)
        {
            return null;
        }

        var named = query with { Name = values.Text(Name).Trim(), Folder = values.Text(Folder).Trim() };
        named = asksForValues && !values.Flag(Values) ? named with { Parameters = [] } : named;
        return await CanUseAsync(named, old) ? await ChangeAsync(old, named) : null;
    }

    /// <summary>Lists the folders that contain queries.</summary>
    /// <returns>Suggestions.</returns>
    private FormChoice[] Folders()
    {
        var folders = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var query in list.Items)
        {
            if (query.Folder.Length == 0)
            {
                continue;
            }

            _ = folders.Add(query.Folder);
        }

        return FormChoice.From([.. folders]);
    }

    /// <summary>Asks before a query with the same name is replaced.</summary>
    /// <param name="named">New query.</param>
    /// <param name="old">Stored query that is replaced anyway, or null.</param>
    /// <returns>Whether the name can be used.</returns>
    private async Task<bool> CanUseAsync(SavedQuery named, SavedQuery? old)
    {
        if (old?.IsSame(named) is true)
        {
            return true;
        }

        foreach (var query in list.Items)
        {
            if (query.IsSame(named))
            {
                return await shell.Dialogs.ConfirmAsync($"Replace the query {named.Path}?", "A query with this name exists already. Its text is replaced.", "Replace query", true);
            }
        }

        return true;
    }

    /// <summary>Changes the name and folder of the selected query, which stays selected.</summary>
    /// <param name="query">Stored query, or null.</param>
    /// <param name="follow">Selects the renamed query instead of the earlier one.</param>
    /// <returns>Completion of the change.</returns>
    private async Task RenameAsync(SavedQuery? query, Action<SavedQuery, SavedQuery> follow)
    {
        if (query is null || await AskAsync($"Rename {query.Path}", "Rename", query, query) is not { } renamed)
        {
            return;
        }

        foreach (var page in shell.Pages.Items)
        {
            if (page is not QueryPage { Stored: { } stored } editor || !stored.IsSame(query))
            {
                continue;
            }

            editor.Stored = renamed;
            editor.Title.Value = editor.Title.Value with { Text = renamed.Name };
        }

        follow(query, renamed);
    }

    /// <summary>Deletes the selected query after asking, and goes on to the next one.</summary>
    /// <param name="query">Stored query, or null.</param>
    /// <param name="leave">Selects the next query.</param>
    /// <returns>Completion of the deletion.</returns>
    private async Task DeleteAsync(SavedQuery? query, Action<SavedQuery> leave)
    {
        if (query is null || !await shell.Dialogs.ConfirmAsync($"Delete the query {query.Path}?", "This deletes its text for ever. No table is changed.", "Delete query", true))
        {
            return;
        }

        leave(query);
        await list.UpdateAsync(queries =>
        {
            var kept = new List<SavedQuery>(queries);
            _ = kept.RemoveAll(query.IsSame);
            return kept;
        });
    }
}
