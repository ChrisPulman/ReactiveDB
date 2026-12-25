// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Files;
using ReactiveDB.UI.Shell;
using ReactiveUI.Primitives;
using ReactiveUI.Primitives.Concurrency;
using ReactiveUI.Primitives.Disposables;

namespace ReactiveDB.UI.Features.DataFiles;

/// <summary>Looks for new files when the window becomes active, and asks what to do with files that exceed their limits.</summary>
internal sealed class FileWatch
{
    /// <summary>Shortest time between two checks.</summary>
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(1);

    /// <summary>Observed application.</summary>
    private readonly AppShell _shell;

    /// <summary>Files that exceeded their limits and that the user has not allowed.</summary>
    private readonly HashSet<string> _refused = [];

    /// <summary>Subscriptions that end with the application.</summary>
    private readonly MultipleDisposable _subscriptions = [];

    /// <summary>Window whose activation is observed, or null.</summary>
    private Window? _window;

    /// <summary>Time of the latest check.</summary>
    private long _checked;

    /// <summary>Whether a check is running.</summary>
    private bool _isChecking;

    /// <summary>Initializes a new instance of the <see cref="FileWatch"/> class.</summary>
    /// <param name="shell">Application.</param>
    private FileWatch(AppShell shell) => _shell = shell;

    /// <summary>Starts to observe the window, the sources and the limits.</summary>
    /// <param name="shell">Application.</param>
    /// <returns>The observer.</returns>
    internal static FileWatch Start(AppShell shell)
    {
        var watch = new FileWatch(shell);
        var scheduler = AvaloniaScheduler.For(Dispatcher.UIThread);
        shell.Explorer.AttachedToVisualTree += watch.OnAttached;
        _ = FileLimits.Exceeded.ObserveOn(scheduler).Subscribe(error => _ = watch.AskAsync(error)).DisposeWith(watch._subscriptions);
        _ = shell.Sources.Added.Subscribe(session => _ = watch.NoticeAsync(session)).DisposeWith(watch._subscriptions);
        _ = shell.Closing.Subscribe(_ => watch.Stop()).DisposeWith(watch._subscriptions);
        return watch;
    }

    /// <summary>Tells whether the user has declined to read a file that exceeds its limits.</summary>
    /// <param name="target">File.</param>
    /// <returns>Whether the limits still stop it.</returns>
    internal bool IsRefused(CommandTarget target) => _refused.Count != 0 && FileEntries.Relation(target) is { } relation && _refused.Contains(relation.Origin.Path);

    /// <summary>Reads a file without limits from now on.</summary>
    /// <param name="target">File.</param>
    /// <returns>Completion of the update.</returns>
    internal async Task AllowAsync(CommandTarget target)
    {
        if (FileEntries.Relation(target) is not { } relation)
        {
            return;
        }

        var path = relation.Origin.Path;
        _ = _refused.Remove(path);
        FileLimits.Allow(path);
        ((FileSession)target.Source).Renew(path);
        await FileEntries.RestartAsync(target);
    }

    /// <summary>Looks for new, changed and removed files of every open source.</summary>
    /// <returns>Completion of the check.</returns>
    internal async Task CheckAsync()
    {
        _shell.Steps.BeginAlone();
        if (_isChecking || (_checked != 0 && Stopwatch.GetElapsedTime(_checked) < Interval))
        {
            return;
        }

        _isChecking = true;
        try
        {
            // The list changes when the user closes a source during the check.
            foreach (var session in new List<IDataSession>(_shell.Sources.Items))
            {
                if (session is not FileSession files)
                {
                    continue;
                }

                await CheckAsync(files);
                _checked = Stopwatch.GetTimestamp();
            }
        }
        catch (Exception error)
        {
            _shell.Work.Report(error);
        }
        finally
        {
            _isChecking = false;
        }
    }

    /// <summary>Looks for new, changed and removed files of one source.</summary>
    /// <param name="session">Source.</param>
    /// <returns>Completion of the check.</returns>
    private async Task CheckAsync(FileSession session)
    {
        var changes = await Task.Run(() => session.RefreshAsync(CancellationToken.None));
        if (changes.IsEmpty || !Contains(session))
        {
            return;
        }

        await _shell.RefreshAsync(session);
        _shell.Work.Report($"{session.Name}: {changes.Text}");
    }

    /// <summary>Tells whether a source is still open.</summary>
    /// <param name="session">Source.</param>
    /// <returns>Whether it is in the list.</returns>
    private bool Contains(IDataSession session)
    {
        foreach (var item in _shell.Sources.Items)
        {
            if (ReferenceEquals(item, session))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Observes the window after the explorer was put into it.</summary>
    /// <param name="sender">Explorer.</param>
    /// <param name="e">Tree.</param>
    private void OnAttached(object? sender, VisualTreeAttachmentEventArgs e)
    {
        if (_window is not null || TopLevel.GetTopLevel(_shell.Explorer) is not Window window)
        {
            return;
        }

        _window = window;
        window.Activated += OnActivated;
    }

    /// <summary>Starts a check.</summary>
    /// <param name="sender">Window.</param>
    /// <param name="e">Not used.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private void OnActivated(object? sender, EventArgs e) => _ = CheckAsync();

    /// <summary>Ends the observation.</summary>
    private void Stop()
    {
        _subscriptions.Dispose();
        _shell.Explorer.AttachedToVisualTree -= OnAttached;
        _window?.Activated -= OnActivated;
    }

    /// <summary>Asks what to do with a file that exceeds its limits. The question comes once for each file.</summary>
    /// <param name="error">Error with the file.</param>
    /// <returns>Completion of the answer.</returns>
    private async Task AskAsync(FileLimitException error)
    {
        var path = error.FilePath;
        if (_shell.IsClosing || FileLimits.IsAllowed(path) || Find(path) is not { } target || !_refused.Add(path))
        {
            return;
        }

        var name = Path.GetFileName(path);
        var isAllowed = await _shell.Dialogs.ConfirmAsync(
            $"Read {name} without a limit?",
            $"{error.Message} Continue only when you trust the file. ReactiveDB can become slow or run out of memory.",
            "Read without a limit",
            danger: true);
        if (isAllowed)
        {
            await AllowAsync(target);
        }
    }

    /// <summary>Finds the entry of a file.</summary>
    /// <param name="path">Full path.</param>
    /// <returns>The entry with its source, or null when another window or test opened the file.</returns>
    private CommandTarget? Find(string path)
    {
        foreach (var session in _shell.Sources.Items)
        {
            if (session is FileSession files && files.FindPath(path) is { } relation)
            {
                return new(_shell, session, relation.Item);
            }
        }

        return null;
    }

    /// <summary>Tells the user when a folder has more files than are listed.</summary>
    /// <param name="session">New source.</param>
    /// <returns>Completion of the answer.</returns>
    private async Task NoticeAsync(IDataSession session)
    {
        const string command = FilesFeature.QueryFiles;
        if (session is not FileSession { Notice: { } notice } files)
        {
            return;
        }

        if (await _shell.Dialogs.ConfirmAsync($"{files.Name} has many files", notice, "Query files as one table…"))
        {
            await _shell.Commands.RunAsync(command, new(_shell, session));
        }
    }
}
