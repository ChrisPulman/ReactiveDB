// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.ExceptionServices;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Hub;
using ReactiveDB.UI.Platform;
using ReactiveDB.UI.State;
using ReactiveUI.Primitives.Signals;

namespace ReactiveDB.UI.Shell;

/// <summary>Opens, finds and closes data sources.</summary>
/// <param name="shell">Application.</param>
internal sealed class SourceList(AppShell shell) : IDisposable
{
    /// <summary>Open sources in the order in which they were opened.</summary>
    private readonly List<IDataSession> _items = [];

    /// <summary>Paths that are being opened with their courses of events, so that a second request does not open them twice.</summary>
    private readonly Dictionary<string, object?> _opening = [];

    /// <summary>Sources whose pages are asked whether they can close.</summary>
    private readonly HashSet<IDataSession> _closing = [];

    /// <summary>Failures that the latest message about files lists, by path.</summary>
    private readonly OrderedDictionary<string, string> _failures = [];

    /// <summary>Latest message about files that could not be opened.</summary>
    private string _failureText = string.Empty;

    /// <summary>Gets the open sources.</summary>
    internal IReadOnlyList<IDataSession> Items => _items;

    /// <summary>Gets a signal raised after a source has appeared in the explorer.</summary>
    internal Signal<IDataSession> Added { get; } = new();

    /// <summary>Gets a signal raised after the pages of a source have closed and before the source itself closes.</summary>
    internal Signal<IDataSession> Removed { get; } = new();

    /// <summary>Gets the questions that other sources ask before a source that they use closes. A false result keeps it open.</summary>
    internal IList<Func<IDataSession, Task<bool>>> Closing { get; } = [];

    /// <summary>Gets the actions that end the use of a source by other sources before it closes.</summary>
    internal IList<Func<IDataSession, Task>> Leaving { get; } = [];

    /// <summary>Gets handlers for files that are not data sources, such as scripts. The first one that returns true has opened the file.</summary>
    internal IList<Func<string, Task<bool>>> Openers { get; } = [];

    /// <summary>Gets questions to ask before a source closes, such as whether others may lose it. Each one tells whether the source can close.</summary>
    internal IList<Func<IDataSession, Task<bool>>> Guards { get; } = [];

    /// <summary>Gets work that must end before a source closes, on a worker thread.</summary>
    internal IList<Func<IDataSession, Task>> Endings { get; } = [];

    /// <summary>Gets or sets the action that opens a recent source with its options again. For a server, it asks for the password.</summary>
    internal Func<RecentSource, Task>? Reconnect { get; set; }

    /// <inheritdoc/>
    public void Dispose()
    {
        Added.Dispose();
        Removed.Dispose();
    }

    /// <summary>Reports whether a source exists only in memory.</summary>
    /// <param name="session">Source.</param>
    /// <returns>Whether closing it discards its tables.</returns>
    internal static bool IsMemory(IDataSession session) => session is HubSession or NativeSession { File: null };

    /// <summary>Closes a source that has opened after the user has given up waiting for it.</summary>
    /// <typeparam name="T">Kind of source.</typeparam>
    /// <param name="session">Open source.</param>
    /// <param name="cancellationToken">Whether the user has given up.</param>
    /// <returns>The source, when the user still waits for it.</returns>
    /// <exception cref="OperationCanceledException">The user has given up, and the source is closed.</exception>
    internal static async Task<T> AcceptAsync<T>(T session, CancellationToken cancellationToken)
        where T : IDataSession
    {
        if (cancellationToken.IsCancellationRequested)
        {
            await session.DisposeAsync().ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
        }

        return session;
    }

    /// <summary>Reports whether a source is about to close, together with its pages.</summary>
    /// <param name="session">Source.</param>
    /// <returns>Whether its pages are being asked.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal bool IsClosing(IDataSession session) => _closing.Contains(session);

    /// <summary>Reports whether a source is open.</summary>
    /// <param name="session">Source.</param>
    /// <returns>Whether it is in the list.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal bool IsOpen(IDataSession session) => _items.Contains(session);

    /// <summary>Finds an open source.</summary>
    /// <param name="location">Local path or location text.</param>
    /// <returns>The source, or null.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal IDataSession? Find(string location) => _items.Find(session => session.Location.Equals(location, IsFile(session) ? StoredPath.Comparison : StringComparison.Ordinal));

    /// <summary>Selects a source that the user wants to open again, and tells that it is open. Someone who has gone on meanwhile only gets the message.</summary>
    /// <param name="open">Open source.</param>
    /// <param name="advice">What else the user can do, or an empty text.</param>
    internal void ShowOpen(IDataSession open, string advice = "")
    {
        if (!shell.Steps.IsLate)
        {
            shell.Explorer.Select(open, null);
        }

        shell.Work.Report($"{open.Name} is already open. {advice}".TrimEnd());
    }

    /// <summary>Opens files and folders supplied by the command line, a drop or the operating system.</summary>
    /// <param name="paths">Local paths.</param>
    /// <returns>Completion of opening. Failures are published together, also with those of an earlier call that are still shown.</returns>
    internal async Task OpenPathsAsync(IReadOnlyList<string> paths)
    {
        shell.Steps.Begin();
        if (!shell.Work.Latest.Value.IsError || shell.Work.Latest.Value.Text != _failureText)
        {
            _failures.Clear();
        }

        foreach (var path in paths)
        {
            if (shell.Work.Latest.Value.IsError)
            {
                // An earlier failure must not be reported again for this path.
                shell.Work.Report(string.Empty);
            }

            await OpenPathAsync(path);
            _ = _failures.Remove(path);
            if (shell.Work.Latest.Value is { IsError: true } failure)
            {
                _failures.Add(path, $"{Path.GetFileName(path)}: {failure.Text}");
            }
        }

        if (_failures.Count == 0)
        {
            return;
        }

        shell.Work.Report(new IOException(string.Join(Environment.NewLine, _failures.Values)));
        _failureText = shell.Work.Latest.Value.Text;
    }

    /// <summary>Opens a path, or selects it when it is already open.</summary>
    /// <param name="path">Local path.</param>
    /// <returns>The source, or null when it could not be opened.</returns>
    internal async Task<IDataSession?> OpenPathAsync(string path)
    {
        shell.Steps.Begin();
        var full = await StoredPath.FullAsync(path);
        if (Find(full) is { } open)
        {
            ShowOpen(open);
            return open;
        }

        if (!_opening.TryAdd(full, shell.Steps.Course))
        {
            shell.Steps.Continue(_opening[full]);
            return null;
        }

        try
        {
            foreach (var opener in Openers)
            {
                if (await opener(full))
                {
                    return Find(full);
                }
            }

            return await OpenAsync($"Opening {Path.GetFileName(full)}", token => SourceFactory.OpenPathAsync(full, token), new(string.Empty, full));
        }
        finally
        {
            _ = _opening.Remove(full);
        }
    }

    /// <summary>Opens a recent source. The user can forget a file that no longer exists.</summary>
    /// <param name="recent">Recent source.</param>
    /// <returns>Completion of opening.</returns>
    internal async Task OpenRecentAsync(RecentSource recent)
    {
        shell.Steps.Begin();
        if (recent.IsServer)
        {
            await (Reconnect?.Invoke(recent) ?? Task.CompletedTask);
            return;
        }

        if (Find(recent.Location) is null)
        {
            // A drive that is not connected answers late. The status bar shows that the command runs, and can end it.
            var (succeeded, isFound) = await shell.Work.RunAsync($"Looking for {recent.Name}", token => Task.Run(() => Path.Exists(recent.Location), token).WaitAsync(token));
            if (!succeeded)
            {
                return;
            }

            if (!isFound)
            {
                await AskMissingAsync(recent);
                return;
            }
        }

        await (recent.IsReadOnly && Reconnect is { } reconnect ? reconnect(recent) : OpenPathAsync(recent.Location));
    }

    /// <summary>Opens a source while the status bar shows the progress.</summary>
    /// <param name="activity">Present-tense description.</param>
    /// <param name="open">Opens the source on a worker thread.</param>
    /// <param name="recent">Entry for the list of recent sources, or null.</param>
    /// <returns>The source, or null when it could not be opened.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal Task<IDataSession?> OpenAsync(string activity, Func<CancellationToken, Task<IDataSession>> open, RecentSource? recent) => OpenAsync(new WorkRequest(activity), open, recent);

    /// <summary>Opens a source while the status bar shows the progress.</summary>
    /// <param name="request">Description of the operation.</param>
    /// <param name="open">Opens the source on a worker thread.</param>
    /// <param name="recent">Entry for the list of recent sources, or null.</param>
    /// <returns>The source, or null when it could not be opened.</returns>
    internal async Task<IDataSession?> OpenAsync(WorkRequest request, Func<CancellationToken, Task<IDataSession>> open, RecentSource? recent)
    {
        shell.Steps.Begin();
        var (succeeded, session) = await shell.Work.RunAsync(request, async (_, token) => await AcceptAsync(await open(token).ConfigureAwait(false), token).ConfigureAwait(false));
        if (!succeeded)
        {
            return null;
        }

        await AddAsync(session!, recent);
        return session;
    }

    /// <summary>Shows an opened source. The application closes it later. When the user has continued with something else meanwhile, the source appears only in the explorer.</summary>
    /// <param name="session">Open source.</param>
    /// <param name="recent">Entry for the list of recent sources, or null.</param>
    /// <returns>Completion of the first catalog read.</returns>
    internal async Task AddAsync(IDataSession session, RecentSource? recent)
    {
        shell.Steps.Begin();
        var page = shell.Pages.Current;
        _items.Add(session);
        if (recent is not null)
        {
            shell.Settings.Update(current => current.WithRecent(recent));
        }

        await shell.Explorer.AddAsync(session, shell.Steps.IsLate);
        if (!_items.Contains(session))
        {
            return;
        }

        // Opening a slow source takes a while, and the user may already type in a page or a search box.
        var isWaiting = !shell.Steps.IsLate && ReferenceEquals(page, shell.Pages.Current);
        Added.OnNext(session);
        if (isWaiting)
        {
            await ShowAsync(session);
        }
        else
        {
            // The explorer can be hidden, and nothing else has changed in the window.
            shell.Work.Report($"{session.Name} is open.");
        }
    }

    /// <summary>Closes a source and its pages after asking about unsaved work.</summary>
    /// <param name="session">Open source.</param>
    /// <returns>Whether the source was closed.</returns>
    internal async Task<bool> CloseAsync(IDataSession session)
    {
        if (!_items.Contains(session))
        {
            return true;
        }

        if (shell.Work.Using(session) is { } running)
        {
            shell.Work.Report(new InvalidOperationException($"{session.Name} is in use. Wait until this finishes, or cancel it: {running.Text}."));
            return false;
        }

        if (!await CanCloseAsync(session) || !_items.Remove(session))
        {
            return false;
        }

        var problem = await WorkTracker.TryAsync(() => shell.Pages.RemoveAsync(session));
        shell.Explorer.Remove(session);
        Removed.OnNext(session);
        problem = await WorkTracker.TryAsync(() => LeaveAsync(session)) ?? problem;
        _ = await shell.Work.RunAsync($"Closing {session.Name}", async _ =>
        {
            await EndAsync(session).ConfigureAwait(false);
            return true;
        });
        if (problem is not null)
        {
            // Closing succeeded, which would have removed an earlier message.
            shell.Work.Report(problem);
        }

        return true;
    }

    /// <summary>Asks before a source closes that others use, or whose tables would be lost.</summary>
    /// <param name="session">Source.</param>
    /// <returns>Whether it can close.</returns>
    internal async Task<bool> CanDiscardAsync(IDataSession session)
    {
        foreach (var guard in Guards)
        {
            if (!await guard(session))
            {
                return false;
            }
        }

        var isMissing = await Task.Run(() => MissingFiles.IsMissing(session));
        if ((!isMissing && !IsMemory(session)) || !await Task.Run(() => LosesTablesAsync(session)))
        {
            return true;
        }

        return await shell.Dialogs.ConfirmAsync(
            $"Discard {session.Name}?",
            isMissing
                ? $"The file of {session.Name} was moved, renamed or deleted, or its drive is not connected. The tables are lost when the database closes. Back it up first if you need them."
                : $"{session.Name} exists only in memory. Its tables are lost when it closes. Export them first if you need them.",
            $"Discard {session.Name}",
            true);
    }

    /// <summary>Closes every source without asking, which happens when the application ends.</summary>
    /// <returns>Completion of closing.</returns>
    internal async Task CloseAllAsync()
    {
        // A source that finishes opening meanwhile is added to the list and closed as well.
        while (_items is [var session, ..])
        {
            _items.RemoveAt(0);
            Removed.OnNext(session);
            if (await WorkTracker.TryAsync(() => Task.Run(() => EndAsync(session))) is { } problem)
            {
                shell.Work.Report(problem);
            }
        }
    }

    /// <summary>Reports whether the location of a source is a path. The names of databases on a server can differ in case only.</summary>
    /// <param name="session">Source.</param>
    /// <returns>Whether it reads a file or a folder.</returns>
    private static bool IsFile(IDataSession session) => session is NativeSession or FileSession || (session is ProviderSession file && file.Provider == ProviderDialect.Sqlite);

    /// <summary>Reports whether tables are lost when a database closes.</summary>
    /// <param name="session">Database whose only copy is in memory.</param>
    /// <returns>Whether it still has tables. SQLite cannot read a deleted file once its connections have ended.</returns>
    private static async Task<bool> LosesTablesAsync(IDataSession session)
    {
        try
        {
            return await HasTablesAsync(session).ConfigureAwait(false);
        }
        catch (Exception) when (session is ProviderSession)
        {
            return false;
        }
    }

    /// <summary>Reports whether a database holds anything that could be lost.</summary>
    /// <param name="session">Database whose only copy is in memory.</param>
    /// <returns>Whether a schema has an entry.</returns>
    private static async Task<bool> HasTablesAsync(IDataSession session)
    {
        if (session is HubSession hub)
        {
            return hub.OwnTables.Count != 0;
        }

        await foreach (var schema in session.BrowseAsync(null, CancellationToken.None).ConfigureAwait(false))
        {
            await foreach (var entry in session.BrowseAsync(schema, CancellationToken.None).ConfigureAwait(false))
            {
                if (entry.Kind is not CatalogKind.Folder || await session.BrowseAsync(entry, CancellationToken.None).AnyAsync().ConfigureAwait(false))
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>Asks everyone who could lose something when a source closes.</summary>
    /// <param name="session">Source.</param>
    /// <returns>Whether it can close.</returns>
    private async Task<bool> CanCloseAsync(IDataSession session)
    {
        _ = _closing.Add(session);
        try
        {
            return await shell.Pages.CanCloseAsync(session) && await CanDiscardAsync(session) && await CanLeaveAsync(session);
        }
        finally
        {
            _ = _closing.Remove(session);
        }
    }

    /// <summary>Asks the other sources whether a source can close.</summary>
    /// <param name="session">Source that is about to close.</param>
    /// <returns>Whether all of them agree.</returns>
    private async Task<bool> CanLeaveAsync(IDataSession session)
    {
        foreach (var question in Closing)
        {
            if (!await question(session))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Ends the use of a source by other sources. An action that fails does not stop the others.</summary>
    /// <param name="session">Source that closes.</param>
    /// <returns>Completion of every action.</returns>
    private async Task LeaveAsync(IDataSession session)
    {
        Exception? problem = null;
        foreach (var action in Leaving)
        {
            problem = await WorkTracker.TryAsync(() => action(session)) ?? problem;
        }

        if (problem is not null)
        {
            ExceptionDispatchInfo.Throw(problem);
        }
    }

    /// <summary>Ends the work of features, then closes a source, also when some of that work fails.</summary>
    /// <param name="session">Source.</param>
    /// <returns>Completion of closing.</returns>
    private async Task EndAsync(IDataSession session)
    {
        Exception? problem = null;
        foreach (var ending in Endings)
        {
            problem = await WorkTracker.TryAsync(() => ending(session)).ConfigureAwait(false) ?? problem;
        }

        problem = await WorkTracker.TryAsync(() => session.DisposeAsync().AsTask()).ConfigureAwait(false) ?? problem;
        MemoryTrim.Shared.AfterClosing();
        if (problem is not null)
        {
            ExceptionDispatchInfo.Throw(problem);
        }
    }

    /// <summary>Asks whether a recent source stays in the list although it was not found.</summary>
    /// <param name="recent">Recent source.</param>
    /// <returns>Completion of the question.</returns>
    private async Task AskMissingAsync(RecentSource recent)
    {
        var forget = await shell.Dialogs.ConfirmAsync(
            $"{recent.Name} was not found",
            $"{recent.Location} does not exist. It may have been moved, renamed or deleted, or its drive is not connected.",
            "Remove from list");
        if (forget)
        {
            shell.Settings.Update(current => current.WithoutRecent(recent));
        }
    }

    /// <summary>Shows what a new source contains: its only table, the page chosen by a feature, or its tables in the explorer.</summary>
    /// <param name="session">Open source.</param>
    /// <returns>Completion of the page.</returns>
    private Task ShowAsync(IDataSession session)
    {
        if (shell.Explorer.OnlyRelation(session) is { Item: { } relation })
        {
            return shell.OpenAsync(session, relation);
        }

        var target = new CommandTarget(shell, session, null, shell.Pages.Current);
        if (shell.Commands.First(CommandPlaces.Opened, target) is { } command)
        {
            return shell.Commands.RunAsync(command, target);
        }

        shell.ShowExplorer?.Invoke();
        return Task.CompletedTask;
    }
}
