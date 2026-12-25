// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Threading;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;
using ReactiveUI.Primitives;

namespace ReactiveDB.UI.Features.Queries;

/// <summary>Opens SQL editors and returns the unsaved ones when their source is opened again.</summary>
internal sealed class QueryPages
{
    /// <summary>Quiet period before changed text is stored.</summary>
    private static readonly TimeSpan SaveDelay = TimeSpan.FromSeconds(2);

    /// <summary>Shared parts of the application.</summary>
    private readonly AppShell _shell;

    /// <summary>Waits until typing pauses.</summary>
    private readonly DispatcherTimer _saving = new() { Interval = SaveDelay };

    /// <summary>Stored editors that belong to this window.</summary>
    private readonly List<SavedEditor> _own = [];

    /// <summary>Number of opened editors.</summary>
    private int _opened;

    /// <summary>Number of untitled editors.</summary>
    private int _number;

    /// <summary>Initializes a new instance of the <see cref="QueryPages"/> class.</summary>
    /// <param name="shell">Application.</param>
    private QueryPages(AppShell shell) => _shell = shell;

    /// <summary>Gets the values entered for parameters.</summary>
    internal ParameterMemory Parameters { get; } = new();

    /// <summary>Gets or sets the action that follows every executed script of an editor.</summary>
    internal Action<QueryPage, QueryRun>? Finished { get; set; }

    /// <summary>Gets or sets the function that saves an editor.</summary>
    internal Func<QueryPage, Task<bool>>? Save { get; set; }

    /// <summary>Follows the sources of an application.</summary>
    /// <param name="shell">Application.</param>
    /// <returns>The editors.</returns>
    internal static QueryPages Create(AppShell shell)
    {
        var pages = new QueryPages(shell);
        pages._saving.Tick += (_, _) => pages.Store();
        shell.OpenEditor = (session, sql, title) => pages.Open(session, sql, title);
        _ = shell.Sources.Added.Subscribe(pages.Restore);
        _ = shell.Closing.Subscribe(_ => pages.Store());
        shell.Sources.Closing.Add(_ =>
        {
            pages.Store();
            return Task.FromResult(true);
        });
        return pages;
    }

    /// <summary>Opens an editor for a new query. The proposed text is selected, so that typing replaces it.</summary>
    /// <param name="session">Source.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void OpenNew(IDataSession session) => Open(session, session.StarterSql, null).Query.Editor.SelectAll();

    /// <summary>Opens an editor.</summary>
    /// <param name="session">Source.</param>
    /// <param name="sql">First text.</param>
    /// <param name="title">Tab text, or null for a numbered editor.</param>
    /// <param name="activates">Whether the editor takes the keyboard.</param>
    /// <returns>The page.</returns>
    internal QueryPage Open(IDataSession session, string sql, string? title, bool activates = true)
    {
        _opened++;
        return Open(session, null, $"query|{_opened}", title ?? NextTitle(), sql, activates);
    }

    /// <summary>Activates or creates a page.</summary>
    /// <param name="session">Source.</param>
    /// <param name="item">Table or view, or null.</param>
    /// <param name="key">Page identity.</param>
    /// <param name="title">Tab text.</param>
    /// <param name="sql">First text.</param>
    /// <param name="activates">Whether the page takes the keyboard.</param>
    /// <returns>The page.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal QueryPage Open(IDataSession session, CatalogItem? item, string key, string title, string sql, bool activates = true) => _shell.Pages.Open(
        key,
        () =>
        {
            var page = QueryPage.Create(_shell, Parameters, session, item, key, title, sql);
            page.Save = Save;
            _ = page.Query.Finished.Subscribe(run => Finished?.Invoke(page, run));
            _ = page.Edited.Subscribe(_ =>
            {
                _saving.Stop();
                _saving.Start();
            });
            return page;
        },
        session,
        activates);

    /// <summary>Activates the editor that shows a stored text, or opens one.</summary>
    /// <param name="session">Source.</param>
    /// <param name="title">Tab text.</param>
    /// <param name="sql">Stored text.</param>
    /// <param name="shows">Recognizes the editor.</param>
    /// <returns>The page.</returns>
    internal QueryPage OpenStored(IDataSession session, string title, string sql, Func<QueryPage, bool> shows)
    {
        foreach (var page in _shell.Pages.Items)
        {
            if (page is not QueryPage editor || !ReferenceEquals(editor.Session, session) || !shows(editor))
            {
                continue;
            }

            _shell.Pages.Activate(editor);
            return editor;
        }

        return Open(session, sql, title);
    }

    /// <summary>Replaces the stored editors that this window knows. Editors that another window stored stay.</summary>
    /// <param name="settings">Stored preferences.</param>
    /// <param name="own">Editors of open sources that this window stored or restored.</param>
    /// <param name="opened">Changed editors of the open sources.</param>
    /// <returns>The editors to store.</returns>
    private static List<SavedEditor> Merge(Settings settings, List<SavedEditor> own, List<SavedEditor> opened)
    {
        if (!settings.RestoreEditors)
        {
            return [];
        }

        List<SavedEditor> editors = [.. settings.Editors ?? []];
        foreach (var editor in own)
        {
            // The query of an editor is another object after the preferences were read from the file.
            var index = editors.FindIndex(stored => (stored.Location, stored.Title, stored.Sql) == (editor.Location, editor.Title, editor.Sql));
            if (index >= 0)
            {
                editors.RemoveAt(index);
            }
        }

        editors.AddRange(opened);
        return editors;
    }

    /// <summary>Numbers an untitled editor. Editors of the last start keep their numbers.</summary>
    /// <returns>A title that no open page has.</returns>
    private string NextTitle()
    {
        var titles = new HashSet<string>(StringComparer.Ordinal);
        foreach (var page in _shell.Pages.Items)
        {
            _ = titles.Add(page.Title.Value.Text);
        }

        string title;
        do
        {
            _number++;
            title = $"Query {_number}";
        }
        while (titles.Contains(title));
        return title;
    }

    /// <summary>Opens the unsaved editors of a source again.</summary>
    /// <param name="session">Opened source.</param>
    private void Restore(IDataSession session)
    {
        if (!_shell.Settings.State.Value.RestoreEditors || SourceList.IsMemory(session))
        {
            return;
        }

        _ = _own.RemoveAll(editor => editor.Location == session.Location);
        foreach (var editor in _shell.Settings.State.Value.Editors ?? [])
        {
            if (editor.Location != session.Location)
            {
                continue;
            }

            var page = Open(session, editor.Sql, editor.Title, _shell.Sources.MovesKeyboard);
            page.File = editor.File;
            page.Stored = editor.Query;
            page.MarkChanged();
            _own.Add(editor);
        }
    }

    /// <summary>Stores the changed editors of open sources and keeps those of closed ones and of other windows.</summary>
    private void Store()
    {
        _saving.Stop();
        List<SavedEditor> opened = [];
        AddOpen(opened);
        HashSet<string> sources = [];
        foreach (var session in _shell.Sources.Items)
        {
            _ = sources.Add(session.Location);
        }

        var stored = _shell.Settings.State.Value;
        var own = _own.FindAll(editor => sources.Contains(editor.Location));
        if (!Merge(stored, own, opened).SequenceEqual(stored.Editors ?? []))
        {
            // Another window can have stored editors since then.
            _shell.Settings.Update(current => current with { Editors = Merge(current, own, opened) });
        }

        _ = _own.RemoveAll(editor => sources.Contains(editor.Location));
        _own.AddRange(opened);
    }

    /// <summary>Lists the changed editors of open sources.</summary>
    /// <param name="editors">Receives the editors.</param>
    private void AddOpen(List<SavedEditor> editors)
    {
        foreach (var page in _shell.Pages.Items)
        {
            if (page is QueryPage { Title.Value: { IsChanged: true } title } query && _shell.Sources.IsOpen(query.Session) && !SourceList.IsMemory(query.Session))
            {
                editors.Add(new(query.Session.Location, title.Text, query.Sql, query.File, query.Stored));
            }
        }
    }
}
