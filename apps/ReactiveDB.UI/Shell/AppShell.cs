// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Features;
using ReactiveDB.UI.State;
using ReactiveDB.UI.State.Code;
using ReactiveDB.UI.Views;
using ReactiveUI.Primitives;
using ReactiveUI.Primitives.Disposables;
using ReactiveUI.Primitives.Signals;

namespace ReactiveDB.UI.Shell;

/// <summary>Everything that the parts of the application share. Features receive it when they register their commands.</summary>
internal sealed class AppShell : IAsyncDisposable
{
    /// <summary>Time that running operations have to remove what they left, such as incomplete files, when the application closes.</summary>
    private static readonly TimeSpan _cleaningTime = TimeSpan.FromSeconds(5);

    /// <summary>Subscriptions between the parts.</summary>
    private readonly MultipleDisposable _owned = [];

    /// <summary>One after the application has started to close its parts.</summary>
    private int _disposed;

    /// <summary>One after features have stored their state for closing.</summary>
    private int _stored;

    /// <summary>Decision about closing that the user still makes, or null.</summary>
    private Task<bool>? _decision;

    /// <summary>Initializes a new instance of the <see cref="AppShell"/> class.</summary>
    /// <param name="settings">Preferences.</param>
    private AppShell(SettingsStore settings) => Settings = settings;

    /// <summary>Gets the preferences.</summary>
    internal SettingsStore Settings { get; }

    /// <summary>Gets the running operations and their outcome.</summary>
    internal WorkTracker Work { get; } = new();

    /// <summary>Gets the open sources with their catalogs.</summary>
    internal ExplorerView Explorer { get; } = ExplorerView.Create();

    /// <summary>Gets the open pages.</summary>
    internal Workspace Pages => field ??= Workspace.Create(this);

    /// <summary>Gets the dialogs.</summary>
    internal DialogHost Dialogs { get; } = DialogHost.Create();

    /// <summary>Gets the file dialogs.</summary>
    internal Files Files => field ??= new(Pages);

    /// <summary>Gets the open sources.</summary>
    internal SourceList Sources => field ??= new(this);

    /// <summary>Gets the watcher of the files of the open databases.</summary>
    internal MissingFiles MissingFiles => field ??= MissingFiles.Watch(this, Pages.Notice);

    /// <summary>Gets the commands.</summary>
    internal CommandList Commands => field ??= new(this);

    /// <summary>Gets a signal raised once before the application closes its pages, so that features can store their state in the preferences.</summary>
    internal Signal<RxVoid> Closing { get; } = new();

    /// <summary>Gets a signal with each source whose catalog changed or is read again.</summary>
    internal Signal<IDataSession> Refreshed { get; } = new();

    /// <summary>Gets a value indicating whether the application is closing. Pages that can restore their content then close without asking.</summary>
    internal bool IsClosing { get; private set; }

    /// <summary>Gets functions that name what features would lose when the application closes, besides the running operations and dialogs.</summary>
    internal List<Func<IReadOnlyList<WorkRequest>>> Unfinished { get; } = [];

    /// <summary>Gets the sections that features add to the page of a table or view.</summary>
    internal List<PageSection> TableSections { get; } = [];

    /// <summary>Gets the sections that features add to the page of a source.</summary>
    internal List<PageSection> SourceSections { get; } = [];

    /// <summary>Gets the views that features offer beside the grid of every query result, such as a chart.</summary>
    internal List<ResultPane> ResultPanes { get; } = [];

    /// <summary>Gets what features keep until the application ends, such as their own files. It is disposed after the pages and sources.</summary>
    internal List<IAsyncDisposable> Owned { get; } = [];

    /// <summary>Gets the sections that features add to the start page. Each one hides itself while it has nothing to offer.</summary>
    internal List<Func<Control>> StartSections { get; } = [];

    /// <summary>Gets or sets a function that finds the catalog search of a source, or null when only visible entries can be searched.</summary>
    internal Func<IDataSession, CatalogSearch?>? Search
    {
        get => Explorer.Search;
        set => Explorer.Search = value;
    }

    /// <summary>Gets or sets the action that opens an editor for a source with SQL and an optional title. Forms use it for their preview.</summary>
    internal Action<IDataSession, string, string?>? OpenEditor { get; set; }

    /// <summary>Gets or sets the action for files that are dropped on the window, or null to open them.</summary>
    internal Func<IReadOnlyList<string>, Task>? DropFiles { get; set; }

    /// <summary>Gets or sets the action that shows the explorer and moves the keyboard to it.</summary>
    internal Action? ShowExplorer { get; set; }

    /// <summary>Gets or sets the action that hides or shows the explorer.</summary>
    internal Action? ToggleExplorer { get; set; }

    /// <summary>Gets or sets a value indicating whether the explorer had the keyboard more recently than the pages.</summary>
    internal bool UsesExplorer { get; set; }

    /// <summary>Gets the number of keys and clicks outside dialogs. A difference tells that the user continued with something else while work was running.</summary>
    internal long Inputs { get; private set; }

    /// <summary>Gets what commands without a menu act on: the explorer entry or the page that was used last.</summary>
    internal CommandTarget Target => (Pages.Current, Explorer.Selected) switch
    {
        ({ Session: { } session } page, _) when !UsesExplorer => new(this, session, page.Item, page),
        (var page, { } node) => new(this, node.Session, node.Item, page),
        ({ Session: { } session } page, null) => new(this, session, page.Item, page),
        (var page, null) => new(this, Sources.Items is [var only] ? only : null, null, page),
    };

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        IsClosing = true;
        var actions = Dialogs.Running;
        Work.Cancel();
        Dialogs.CloseAll();
        await EndAsync(() =>
        {
            Store();
            return Task.CompletedTask;
        });
        await Work.EndAsync(_cleaningTime, actions);
        await EndAsync(() => Pages.RemoveAsync(null));
        await EndAsync(Sources.CloseAllAsync);
        await EndAsync(Settings.FlushAsync);
        foreach (var owned in Owned)
        {
            await EndAsync(() => owned.DisposeAsync().AsTask());
        }

        _owned.Dispose();
        Pages.Dispose();
        Explorer.Dispose();
        Sources.Dispose();
        Closing.Dispose();
        Refreshed.Dispose();
        Work.Dispose();
    }

    /// <summary>Creates the parts and registers every feature.</summary>
    /// <param name="settings">Preferences.</param>
    /// <returns>The application.</returns>
    internal static AppShell Create(SettingsStore settings)
    {
        var shell = new AppShell(settings);
        shell.Search = SourceSearch.For;
        FeatureList.Register(shell);
        shell.Dialogs.Report = shell.Work.Report;
        var explorer = shell.Explorer;
        explorer.Commands = node => shell.Commands.ContextMenu(shell.TargetOf(node));
        explorer.KeyCommand = shell.RunKey;
        explorer.DragText = static node => Names.Of(node.Session, node.Item);
        _ = explorer.Activated.Subscribe(node => _ = shell.OpenAsync(node.Session, node.Item)).DisposeWith(shell._owned);
        _ = shell.Pages.Activated.Subscribe(shell.OnActivated).DisposeWith(shell._owned);
        _ = shell.MissingFiles.DisposeWith(shell._owned);
        return shell;
    }

    /// <summary>Counts a key or a click. An answer to a dialog does not tell that the user is busy.</summary>
    internal void CountInput() => Inputs += Dialogs.IsOpen ? 0 : 1;

    /// <summary>Reports whether a dialog that follows work in the background would interrupt the user.</summary>
    /// <param name="inputs">Number of keys and clicks when the work started.</param>
    /// <returns>Whether the user has continued with something else since then, or uses another dialog.</returns>
    internal bool Interrupts(long inputs) => Inputs != inputs || Dialogs.IsOpen;

    /// <summary>Opens a catalog entry with the first command that accepts it, as a double-click does.</summary>
    /// <param name="session">Source.</param>
    /// <param name="item">Catalog entry, or null for the source.</param>
    /// <returns>Completion of the command.</returns>
    internal Task OpenAsync(IDataSession session, CatalogItem? item)
    {
        var target = new CommandTarget(this, session, item, Pages.Current);
        if (Commands.First(CommandPlaces.Activate, target) is { } command)
        {
            return Commands.RunAsync(command, target);
        }

        if (Explorer.IsSearching)
        {
            Explorer.ClearSearch();
            Explorer.Select(session, item);
        }

        return Task.CompletedTask;
    }

    /// <summary>Opens the page of a table or view, or shows it when it is already open.</summary>
    /// <param name="session">Source.</param>
    /// <param name="item">Table or view.</param>
    /// <param name="section">Identity of the section to show, or null.</param>
    /// <returns>The page, or null when no section can show this table.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal SectionPage? OpenTable(IDataSession session, CatalogItem item, string? section = null) =>
        SectionPage.Open(TablesFeature.Kind, new(this, session, item), TableSections, section);

    /// <summary>Opens the page of a source, or shows it when it is already open.</summary>
    /// <param name="session">Source.</param>
    /// <param name="section">Identity of the section to show, or null.</param>
    /// <returns>The page, or null when no section can show this source.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal SectionPage? OpenSource(IDataSession session, string? section = null) =>
        SectionPage.Open(TablesFeature.SourceKind, new(this, session), SourceSections, section);

    /// <summary>Reads the catalog of a source again after a change. Expansion, selection and scroll position stay.</summary>
    /// <param name="session">Changed source.</param>
    /// <returns>Completion of the read.</returns>
    internal Task RefreshAsync(IDataSession session)
    {
        SourceNames.Of(session).Refresh();
        Refreshed.OnNext(session);
        return Explorer.RefreshAsync(session);
    }

    /// <summary>Asks about unsaved work and in-memory databases before the application closes.</summary>
    /// <returns>Whether the application can close.</returns>
    internal async Task<bool> CanCloseAsync()
    {
        IsClosing = true;
        var closes = false;
        var decision = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        _decision = decision.Task;
        try
        {
            closes = await CanCloseAllAsync();
        }
        finally
        {
            IsClosing = closes;
            _decision = null;
            decision.SetResult(closes);
        }

        if (closes)
        {
            Store();
        }

        return closes;
    }

    /// <summary>Reports whether the result of an operation is still wanted. While the user is asked about closing, it waits for the answer.</summary>
    /// <returns>Whether the application stays open.</returns>
    internal async Task<bool> StaysOpenAsync() => _decision is { } decision ? !await decision : !IsClosing;

    /// <summary>Runs one step of closing. A failure is shown while the window is still open, and it does not keep the other parts open.</summary>
    /// <param name="step">Step.</param>
    /// <returns>Completion of the step.</returns>
    private async Task EndAsync(Func<Task> step)
    {
        if (await WorkTracker.TryAsync(step) is { } problem)
        {
            Work.Report(problem);
        }
    }

    /// <summary>Asks once about everything that is running and would be lost. Work that only reads for the display is stopped without a question.</summary>
    /// <returns>Whether it can be stopped.</returns>
    private async Task<bool> CanStopAsync()
    {
        var lost = new List<(string Text, string Loss)>();
        foreach (var item in (WorkItem[])[.. Work.Items.Value, .. Dialogs.Running])
        {
            // The user has given up what is being canceled already.
            Add(item.Text, item.IsCanceling ? null : item.Loss);
        }

        foreach (var unfinished in Unfinished)
        {
            foreach (var request in unfinished())
            {
                Add(request.Text, request.Loss);
            }
        }

        if (lost.Count == 0)
        {
            return true;
        }

        var lines = string.Join('\n', lost.ConvertAll(static item => $"{item.Text}: {item.Loss}"));
        var (title, text) = lost is [var only]
            ? ($"Stop \"{only.Text}\"?", $"It is not complete yet. Closing the window stops it. {only.Loss}")
            : ($"Stop {lost.Count:N0} running operations?", $"They are not complete yet. Closing the window stops them.\n\n{lines}");
        return await Dialogs.ConfirmAsync(title, text, "Stop and close", true);

        void Add(string name, string? loss)
        {
            if (loss is not null)
            {
                lost.Add((name, loss));
            }
        }
    }

    /// <summary>Asks about the running work, and then about every page and source in turn.</summary>
    /// <returns>Whether all of them can close.</returns>
    private async Task<bool> CanCloseAllAsync()
    {
        if (!await CanStopAsync() || !await Pages.CanCloseAsync(null))
        {
            return false;
        }

        foreach (var session in (IDataSession[])[.. Sources.Items])
        {
            if (!await Sources.CanDiscardAsync(session))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Lets features store their state once.</summary>
    private void Store()
    {
        if (Interlocked.Exchange(ref _stored, 1) == 0)
        {
            Closing.OnNext(RxVoid.Default);
        }
    }

    /// <summary>Selects the source of an activated page without moving the keyboard.</summary>
    /// <param name="page">Page, or null when none is open.</param>
    private void OnActivated(IPage? page)
    {
        UsesExplorer = page is null;
        MissingFiles.Show();
        if (page is { Session: { } session })
        {
            Explorer.Select(session, page.Item);
        }
    }

    /// <summary>Creates the target of an explorer entry.</summary>
    /// <param name="node">Entry.</param>
    /// <returns>The target.</returns>
    private CommandTarget TargetOf(ExplorerNode node) => new(this, node.Session, node.Item, Pages.Current);

    /// <summary>Runs the command of F2 or Delete for an explorer entry.</summary>
    /// <param name="node">Entry.</param>
    /// <param name="key">Pressed key.</param>
    /// <returns>Whether a command applies.</returns>
    private bool RunKey(ExplorerNode node, Avalonia.Input.Key key)
    {
        var target = TargetOf(node);
        if (Commands.Find(key is Avalonia.Input.Key.F2 ? CommandIds.Rename : CommandIds.Drop) is not { } command || !command.IsReady(target))
        {
            return false;
        }

        _ = Commands.RunAsync(command, target);
        return true;
    }
}
