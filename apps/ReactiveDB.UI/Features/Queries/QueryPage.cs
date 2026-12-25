// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.LogicalTree;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Results;
using ReactiveDB.UI.Data.Stored;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;
using ReactiveDB.UI.State.Code;
using ReactiveDB.UI.Views;
using ReactiveUI.Primitives;
using ReactiveUI.Primitives.Signals;

namespace ReactiveDB.UI.Features.Queries;

/// <summary>A SQL editor with its results.</summary>
internal sealed class QueryPage : IPage, IRowsOwner
{
    /// <summary>Height of the value viewer.</summary>
    private const double InspectorHeight = 260;

    /// <summary>Name of the remembered splitter.</summary>
    private const string SplitName = "query";

    /// <summary>Shared parts of the application.</summary>
    private readonly AppShell _shell;

    /// <summary>Editor and results.</summary>
    private readonly QueryView _view;

    /// <summary>Follows changes of the catalog, or null.</summary>
    private IDisposable? _refreshing;

    /// <summary>Whether the text is work that exists nowhere else, although it was not typed in this page.</summary>
    private bool _isUnsaved;

    /// <summary>Initializes a new instance of the <see cref="QueryPage"/> class.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="view">Editor and results.</param>
    /// <param name="key">Page identity.</param>
    /// <param name="title">Tab text.</param>
    private QueryPage(AppShell shell, QueryView view, string key, string title)
    {
        _shell = shell;
        _view = view;
        Key = key;
        Title = new(new(title, view.Session.Name));
    }

    /// <inheritdoc/>
    public Control View => _view;

    /// <inheritdoc/>
    public StateSignal<PageTitle> Title { get; }

    /// <inheritdoc/>
    public IDataSession Session => _view.Session;

    /// <inheritdoc/>
    public string Key { get; }

    /// <inheritdoc/>
    public CatalogItem? Item { get; private init; }

    /// <inheritdoc/>
    public IReadOnlyList<Control> Areas => [_view, _view.Results];

    /// <inheritdoc/>
    public RowsOffer? Offer
    {
        get
        {
            var outcome = _view.Results.Selected;
            var sql = outcome?.Sql ?? _view.Current?.Sql ?? Sql;
            return SqlScript.IsReadOnly(sql)
                ? new(Item?.Name ?? "results", Session, Item, sql, outcome?.Rows) { IsComplete = outcome is { Rows: not null, Truncated: false, Duration: not null }, Parameters = _view.Parameters }
                : null;
        }
    }

    /// <summary>Gets or sets the script.</summary>
    internal string Sql
    {
        get => _view.Sql;
        set => _view.Sql = value;
    }

    /// <summary>Gets the selected part of the script, or the whole script.</summary>
    internal string Statement => _view.Statement;

    /// <summary>Gets the editor and its results.</summary>
    internal QueryView Query => _view;

    /// <summary>Gets a signal raised when the user changes the text.</summary>
    internal Signal<QueryPage> Edited { get; } = new();

    /// <summary>Gets or sets the SQL file that the page shows, or null.</summary>
    internal SqlFile? File { get; set; }

    /// <summary>Gets or sets the named query that the page shows, or null.</summary>
    internal SavedQuery? Stored { get; set; }

    /// <summary>Gets or sets the function that saves the page.</summary>
    internal Func<QueryPage, Task<bool>>? Save { get; set; }

    /// <summary>Gets or sets the last save of the page, which the next one waits for.</summary>
    internal Task Saving { get; set; } = Task.CompletedTask;

    /// <summary>Gets a value indicating whether the page has been closed.</summary>
    internal bool IsClosed { get; private set; }

    /// <summary>Gets the number of the present text, which grows with each change.</summary>
    internal long Version => _view.Editor.Buffer.Text.Version;

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        // Changes of the text arrive later, when the page may have gone already.
        IsClosed = true;
        _refreshing?.Dispose();
        await _view.DisposeAsync();
        Edited.Dispose();
        Title.Dispose();
    }

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Focus() => _view.FocusEditor();

    /// <inheritdoc/>
    public bool HandleKey(Key key, KeyModifiers modifiers)
    {
        switch (key)
        {
            case Avalonia.Input.Key.F5 when modifiers == KeyModifiers.None:
            {
                _view.Run();
                return true;
            }

            case Avalonia.Input.Key.Escape when _view.CanCancel:
            {
                _view.Cancel();
                return true;
            }

            default:
            {
                return false;
            }
        }
    }

    /// <inheritdoc/>
    public async ValueTask<bool> CanCloseAsync()
    {
        if (!await CanStopAsync())
        {
            return false;
        }

        // The text returns when the source is opened again. That is of no use for a source that exists only in memory.
        var returns = (_shell.IsClosing || _shell.Sources.IsClosing(Session)) && _shell.Settings.State.Value.RestoreEditors && !SourceList.IsMemory(Session);
        return !Title.Value.IsChanged || returns || await CanDiscardAsync();
    }

    /// <summary>Creates a page.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="memory">Earlier values of parameters.</param>
    /// <param name="session">Source.</param>
    /// <param name="item">Table or view that the page shows, or null.</param>
    /// <param name="key">Page identity.</param>
    /// <param name="title">Tab text.</param>
    /// <param name="sql">First text.</param>
    /// <returns>The page.</returns>
    internal static QueryPage Create(AppShell shell, ParameterMemory memory, IDataSession session, CatalogItem? item, string key, string title, string sql)
    {
        QueryPage? page = null;
        var actions = new QueryActions(
            () => Run(CommandIds.Import),
            _ => Run(CommandIds.Export),
            (name, text) => _ = shell.Dialogs.ShowAsync(name, CreateInspector(text), null, null))
        {
            Panes = shell.ResultPanes,
            Prepare = new QueryGate(shell, session, memory).PrepareAsync,
            Steps = shell.Steps,
            Storage = () => CreateStorage(shell),
            Menu = () => shell.Commands.Menu(CommandPlaces.EditorMenu, new(shell, session, item, page)),
        };
        var view = QueryView.Create(session, shell.Settings, shell.Work, actions);
        view.CatalogChanged = () =>
        {
            _ = shell.RefreshAsync(session);
        };
        view.Load(sql);
        page = new(shell, view, key, title) { Item = item };
        page.Connect();
        return page;

        void Run(string command) => _ = shell.Commands.RunAsync(command, new(shell, session, item, page));
    }

    /// <summary>Creates the storage for the rows of a query, with the limits of the preferences.</summary>
    /// <param name="shell">Application.</param>
    /// <returns>The storage.</returns>
    internal static ResultStorage CreateStorage(AppShell shell)
    {
        const int megabyteBits = 20;
        var settings = shell.Settings.State.Value;
        return new(ResultStorage.DefaultDirectory, (long)settings.ResultMemory << megabyteBits, (long)settings.ResultDisk << megabyteBits);
    }

    /// <summary>Marks the text as work that is not saved, although it was not typed in this page.</summary>
    internal void MarkChanged()
    {
        _isUnsaved = true;
        OnChanged();
    }

    /// <summary>Remembers that the text was stored, unless it changed in the meantime.</summary>
    /// <param name="version">Number of the stored text.</param>
    internal void MarkSaved(long version)
    {
        if (version != Version)
        {
            return;
        }

        _isUnsaved = false;
        _view.Editor.Buffer.MarkSaved();
        OnChanged();
    }

    /// <summary>Inserts text at the caret, replacing the selection.</summary>
    /// <param name="text">Text, such as a table name.</param>
    internal void Insert(string text)
    {
        _view.Editor.Buffer.Insert(text);
        _view.FocusEditor();
    }

    /// <summary>Shows a complete value, which the grid shortens to one line.</summary>
    /// <param name="text">Complete value.</param>
    /// <returns>The viewer.</returns>
    private static TextBox CreateInspector(string text) =>
        new() { Text = text, IsReadOnly = true, AcceptsReturn = true, TextWrapping = Avalonia.Media.TextWrapping.Wrap, FontFamily = Build.Monospace, MinHeight = InspectorHeight };

    /// <summary>Asks before closing undoes an open transaction, or stops a script that changes data.</summary>
    /// <returns>Whether the page can close.</returns>
    private Task<bool> CanStopAsync()
    {
        if (_view.InTransaction)
        {
            return _shell.Dialogs.ConfirmAsync(
                $"Close {Title.Value.Text} and undo its transaction?",
                $"A transaction of this editor on {Session.Name} is still open. Closing undoes its changes. Cancel and select Commit to keep them.",
                "Close and undo",
                true);
        }

        return !_view.Bar.IsRunning || SqlScript.IsReadOnly(_view.Current!.Sql)
            ? Task.FromResult(true)
            : _shell.Dialogs.ConfirmAsync(
                $"Stop the script of {Title.Value.Text} and close it?",
                $"The script is still running on {Session.Name}. Closing stops it and undoes what it has not saved yet. Cancel to wait for its end.",
                "Stop and close",
                true);
    }

    /// <summary>Asks whether changed text is saved, discarded or kept open.</summary>
    /// <returns>Whether the page can close.</returns>
    private async Task<bool> CanDiscardAsync()
    {
        var isSaving = false;
        var save = Build.Action("Save", "Store the text before the page closes", () =>
        {
            isSaving = true;
            _shell.Dialogs.Dismiss();
        });
        var where = (File, Stored) switch
        {
            ({ } file, _) => $"The last changes are not in {file.Path} yet.",
            (_, { } query) => $"The last changes are not in the saved query {query.Path} yet.",
            _ => $"The SQL text for {Session.Name} is not saved.",
        };
        var isDiscarded = await _shell.Dialogs.ShowAsync(
            $"Discard the changes in {Title.Value.Text}?",
            Build.Text(where),
            "Discard changes",
            static (_, _) => Task.CompletedTask,
            new() { IsDanger = true, StartsOnClose = true, Extra = Save is null ? [] : [save] });
        if (isDiscarded || !isSaving || !await Save!(this))
        {
            return isDiscarded;
        }

        if (!Title.Value.IsChanged)
        {
            return true;
        }

        // The editor accepts text again as soon as the question has gone.
        _shell.Work.Report($"{Title.Value.Text} was changed while it was saved, so it stays open.");
        return false;
    }

    /// <summary>Follows the text and accepts dropped names.</summary>
    private void Connect()
    {
        var editor = _view.Editor;
        _ = editor.Buffer.Changed.Subscribe(_ => OnChanged());
        if (SchemaChooser.Add(_view) is { } chooser)
        {
            _ = _view.Finished.Subscribe(run => chooser.FollowAsync(run).Watch());
            _refreshing = _shell.Refreshed.Where(session => ReferenceEquals(session, _view.Session)).Subscribe(_ => chooser.LoadAsync().Watch());
        }

        DragDrop.SetAllowDrop(editor, true);
        DragDrop.AddDragOverHandler(editor, OnDragOver);
        DragDrop.AddDropHandler(editor, OnDrop);
        foreach (var descendant in _view.GetLogicalDescendants())
        {
            if (descendant is not GridSplitter { Parent: Grid grid } splitter)
            {
                continue;
            }

            SplitMemory.Follow(grid, splitter, SplitName, "Height of the editor", _shell.Settings);
            break;
        }
    }

    /// <summary>Reports whether the text contains work that is not saved.</summary>
    private void OnChanged()
    {
        if (IsClosed)
        {
            return;
        }

        var buffer = _view.Editor.Buffer;
        var isKept = File is not null || Stored is not null;
        var changed = (_isUnsaved || !buffer.IsSaved) && (isKept || !buffer.Text.IsBlank);
        if (changed != Title.Value.IsChanged)
        {
            Title.Value = Title.Value with { IsChanged = changed };
        }

        Edited.OnNext(this);
    }

    /// <summary>Accepts names from the explorer and text, and shows with the caret where they will be inserted.</summary>
    /// <param name="sender">Editor.</param>
    /// <param name="e">Drag details.</param>
    private void OnDragOver(object? sender, DragEventArgs e)
    {
        if (e.DataTransfer.Contains(DataFormat.File) || !e.DataTransfer.Contains(DataFormat.Text))
        {
            return;
        }

        _view.Editor.Buffer.Selection = new(_view.Editor.PositionAt(e.GetPosition(_view.Editor)));
        _view.FocusEditor();
        e.DragEffects = DragDropEffects.Copy;
        e.Handled = true;
    }

    /// <summary>Inserts dropped text under the pointer.</summary>
    /// <param name="sender">Editor.</param>
    /// <param name="e">Drop details.</param>
    private void OnDrop(object? sender, DragEventArgs e)
    {
        if (e.DataTransfer.Contains(DataFormat.File) || e.DataTransfer.TryGetText() is not { } text)
        {
            return;
        }

        _view.Editor.Buffer.Selection = new(_view.Editor.PositionAt(e.GetPosition(_view.Editor)));
        Insert(text);
        e.Handled = true;
    }
}
