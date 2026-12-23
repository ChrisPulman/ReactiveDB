// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Headless;
using Avalonia.Threading;
using ReactiveDB.UI.State;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Tests.Views;

/// <summary>Runs interface checks on one shared headless thread.</summary>
internal static class Interface
{
    /// <summary>Longest wait for background work.</summary>
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(20);

    /// <summary>Time between condition checks.</summary>
    private static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(10);

    /// <summary>Headless application.</summary>
    private static readonly Lazy<HeadlessUnitTestSession> Session = new(static () => HeadlessUnitTestSession.StartNew(typeof(App)));

    /// <summary>Runs a check in a new window with temporary preferences.</summary>
    /// <param name="check">Interface check.</param>
    /// <returns>Completion of the check.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static Task RunAsync(Func<App, MainView, Task> check) => Session.Value.Dispatch(
        async () =>
        {
            using var settings = new SettingsStore(null);
            var application = (App)Avalonia.Application.Current!;
            application.Follow(settings);
            var view = MainView.Create(settings);
            var window = MainWindow.Create(view);
            window.Show();
            try
            {
                await check(application, view);
            }
            finally
            {
                await view.DisposeAsync();
                window.Close();
            }

            return true;
        },
        CancellationToken.None);

    /// <summary>Waits for a condition while the interface keeps running.</summary>
    /// <param name="condition">Expected state.</param>
    /// <returns>Completion when the state is reached.</returns>
    internal static async Task UntilAsync(Func<bool> condition)
    {
        using var limit = new CancellationTokenSource(Limit);
        using var timer = new PeriodicTimer(Interval);
        while (!condition())
        {
            _ = await timer.WaitForNextTickAsync(limit.Token);
        }

        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>Finds the first control of a type.</summary>
    /// <typeparam name="T">Control type.</typeparam>
    /// <param name="root">Search root.</param>
    /// <param name="matches">Additional condition.</param>
    /// <returns>The control.</returns>
    /// <exception cref="InvalidOperationException">No control matches.</exception>
    internal static T Find<T>(Avalonia.Visual root, Func<T, bool>? matches = null)
        where T : class
    {
        Dispatcher.UIThread.RunJobs();
        foreach (var visual in Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(root))
        {
            if (visual is T control && (matches is null || matches(control)))
            {
                return control;
            }
        }

        throw new InvalidOperationException($"No {typeof(T).Name} is visible.");
    }
}
