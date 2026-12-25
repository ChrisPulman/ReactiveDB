// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.Threading;
using ReactiveDB.UI.Platform;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Features.Sources;

/// <summary>Opens files in this window that later starts of the application hand over.</summary>
/// <param name="shell">Shared parts of the application.</param>
/// <param name="window">Window that shows the files.</param>
internal sealed class OtherStarts(AppShell shell, Window window)
{
    /// <summary>Receives files until the window closes.</summary>
    /// <param name="shell">Shared parts of the application.</param>
    /// <param name="window">Window that shows the files.</param>
    /// <returns>Completion after the window closed.</returns>
    internal static async Task ListenAsync(AppShell shell, Window window)
    {
        using var closing = new CancellationTokenSource();
        var starts = new OtherStarts(shell, window);
        EventHandler stop = (_, _) => closing.Cancel();
        window.Closed += stop;
        try
        {
            var instance = new RunningInstance(SettingsStore.DefaultPath);
            await Task.Run(() => instance.ListenAsync(starts.Receive, closing.Token));
        }
        finally
        {
            window.Closed -= stop;
        }
    }

    /// <summary>Receives paths on a worker thread.</summary>
    /// <param name="paths">Paths.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private void Receive(string[] paths) => Dispatcher.UIThread.Post(
        static state =>
        {
            var (starts, received) = ((OtherStarts Starts, string[] Paths))state!;
            starts.Open(received);
        },
        (this, paths));

    /// <summary>Opens paths and brings the window to the front.</summary>
    /// <param name="paths">Paths.</param>
    private void Open(string[] paths)
    {
        if (window.WindowState is WindowState.Minimized)
        {
            window.WindowState = WindowState.Normal;
        }

        window.Activate();
        _ = shell.Sources.OpenPathsAsync(paths);
    }
}
