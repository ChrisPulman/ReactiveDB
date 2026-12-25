// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Threading;
using ReactiveDB.UI.State;
using ReactiveDB.UI.Tests.Views;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Tests.Features.Sources;

/// <summary>Opens the application with a folder for its settings, as a user has it.</summary>
internal static class StoredView
{
    /// <summary>Runs a check in a new window.</summary>
    /// <param name="folder">Folder of the settings.</param>
    /// <param name="check">Check.</param>
    /// <returns>Completion after the window closed.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static Task RunAsync(string folder, Func<MainView, Task> check) => Interface.RunAsync(async _ =>
    {
        using var settings = new SettingsStore(Path.Combine(folder, "settings.json"));
        var view = MainView.Create(settings);
        var window = MainWindow.Create(view);
        window.Show();
        Dispatcher.UIThread.RunJobs();
        try
        {
            await check(view);
        }
        finally
        {
            await view.DisposeAsync();
            window.Content = null;
            window.Close();
            Dispatcher.UIThread.RunJobs();
        }
    });
}
