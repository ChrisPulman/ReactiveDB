// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Native;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Features.Web;

/// <summary>Keeps track of downloads, so that two of them never use the same name and closing the window leaves nothing incomplete behind.</summary>
/// <param name="shell">Application.</param>
internal sealed class WebTransfers(AppShell shell) : IAsyncDisposable
{
    /// <summary>Protects the names, which worker threads check.</summary>
    private readonly Lock _gate = new();

    /// <summary>Files and folders that are being written.</summary>
    private readonly HashSet<string> _targets = NativeWords.Set();

    /// <summary>Running downloads with their final paths.</summary>
    private readonly Dictionary<string, Task> _running = NativeWords.Map<Task>();

    /// <summary>Open question about closing the window, or null.</summary>
    private Task<bool>? _question;

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        // The application has canceled them. They still have to remove their incomplete files.
        foreach (var task in (Task[])[.. _running.Values])
        {
            await task;
        }
    }

    /// <summary>Suggests the folder of the latest download, or the one that browsers use.</summary>
    /// <returns>An existing folder.</returns>
    internal async Task<string> FolderAsync() =>
        shell.Settings.State.Value.WebFolder is { Length: > 0 } latest && await Task.Run(() => Directory.Exists(latest)) ? latest : await shell.Files.DownloadsAsync();

    /// <summary>Remembers the folder for the next download.</summary>
    /// <param name="folder">Chosen folder.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Remember(string folder) => shell.Settings.Update(settings => settings with { WebFolder = folder });

    /// <summary>Reserves a name until <see cref="RunAsync"/> has ended or <see cref="Release"/> is called.</summary>
    /// <param name="path">Final path.</param>
    /// <exception cref="InputException">Another download writes there.</exception>
    internal void Reserve(string path)
    {
        lock (_gate)
        {
            if (!_targets.Add(path))
            {
                throw new InputException($"{Path.GetFileName(path)} is being downloaded to this folder already. Enter another name.");
            }
        }
    }

    /// <summary>Gives a reserved name back.</summary>
    /// <param name="path">Final path.</param>
    internal void Release(string path)
    {
        lock (_gate)
        {
            _ = _targets.Remove(path);
        }
    }

    /// <summary>Runs a download whose name is reserved. Call it from the interface thread.</summary>
    /// <typeparam name="T">Type of the result.</typeparam>
    /// <param name="path">Final path.</param>
    /// <param name="download">Download, which reports its failures itself.</param>
    /// <returns>Result of the download.</returns>
    internal async Task<T> RunAsync<T>(string path, Func<Task<T>> download)
    {
        var task = download();
        _running[path] = task;
        try
        {
            return await task;
        }
        finally
        {
            _ = _running.Remove(path);
            Release(path);
        }
    }

    /// <summary>Reports whether the result of a download is still wanted. While the user is asked about closing, it waits for the answer.</summary>
    /// <returns>Whether the application stays open.</returns>
    internal async Task<bool> StaysOpenAsync() => _question is { } question ? !await question : !shell.IsClosing;

    /// <summary>Asks before the window closes during a download.</summary>
    /// <returns>Whether it can close.</returns>
    internal async Task<bool> CanCloseAsync()
    {
        if (_running.Count == 0)
        {
            return true;
        }

        var (title, text) = _running.Count == 1
            ? ("Stop the download?", $"{Path.GetFileName(new List<string>(_running.Keys)[0])} is not complete yet. Closing the window stops the download and removes what has arrived.")
            : ($"Stop {_running.Count:N0} downloads?", "They are not complete yet. Closing the window stops them and removes what has arrived.");
        _question = shell.Dialogs.ConfirmAsync(title, text, "Stop and close");
        try
        {
            return await _question;
        }
        finally
        {
            _question = null;
        }
    }
}
