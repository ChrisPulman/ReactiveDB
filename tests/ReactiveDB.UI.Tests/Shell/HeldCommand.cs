// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.Tests.Views;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Tests.Shell;

/// <summary>A command with a shortcut that waits like slow work before its last step.</summary>
internal sealed class HeldCommand
{
    /// <summary>Key of the command.</summary>
    internal const PhysicalKey Shortcut = PhysicalKey.F9;

    /// <summary>Name in menus and in the palette.</summary>
    internal const string Title = "Held command";

    /// <summary>Application view.</summary>
    private readonly MainView _view;

    /// <summary>Holds the command.</summary>
    private readonly TaskCompletionSource _gate = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>The command after its first start. A key that is held down starts it only once.</summary>
    private Task? _running;

    /// <summary>Initializes a new instance of the <see cref="HeldCommand"/> class.</summary>
    /// <param name="view">Application view.</param>
    private HeldCommand(MainView view) => _view = view;

    /// <summary>Gets a value indicating whether the command was started.</summary>
    internal bool IsStarted => _running is not null;

    /// <summary>Gets the completion of the command.</summary>
    internal Task Completion => _running ?? Task.CompletedTask;

    /// <summary>Adds a command that waits when it is started. It is the first one of every menu.</summary>
    /// <param name="view">Application view.</param>
    /// <param name="last">What the command does when the wait ends.</param>
    /// <param name="id">Identifier, which can be the one of a command that it replaces.</param>
    /// <param name="places">Menus that offer the command.</param>
    /// <returns>The command.</returns>
    internal static HeldCommand Create(MainView view, Func<Task> last, string id = "held", CommandPlaces places = CommandPlaces.None)
    {
        var held = new HeldCommand(view);
        view.Shell.Commands.Register(new AppCommand(id, Title, CommandGroup.Open, _ => held.Start(last)) { Gesture = new(Key.F9), IsGlobal = true, Places = places, Order = int.MinValue });
        return held;
    }

    /// <summary>Presses the key of a command that waits, and leaves the command waiting.</summary>
    /// <param name="view">Application view.</param>
    /// <param name="last">What the command does when the wait ends.</param>
    /// <param name="repeats">How often the key repeats before it is released.</param>
    /// <returns>The command.</returns>
    internal static HeldCommand Press(MainView view, Func<Task> last, int repeats = 0)
    {
        var held = Create(view, last);
        var window = TopLevel.GetTopLevel(view)!;
        for (var index = 0; index <= repeats; index++)
        {
            window.KeyPressQwerty(Shortcut, RawInputModifiers.None);
        }

        window.KeyReleaseQwerty(Shortcut, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        return held;
    }

    /// <summary>Starts the command. Later starts while it waits belong to the first one.</summary>
    /// <param name="last">What the command does when the wait ends.</param>
    /// <returns>Completion of the command.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal Task Start(Func<Task> last) => _running ??= RunAsync(last);

    /// <summary>Ends the wait.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Release() => _gate.SetResult();

    /// <summary>Ends the wait after the user has typed something else.</summary>
    /// <param name="text">Text.</param>
    internal void ReleaseAfter(string text)
    {
        Interface.Type(_view, text);
        Release();
    }

    /// <summary>Waits on a worker thread, as an operation in the status bar does.</summary>
    /// <param name="last">What follows.</param>
    /// <returns>Completion of the command.</returns>
    private async Task RunAsync(Func<Task> last)
    {
        _ = await _view.Shell.Work.RunAsync("Waiting", async _ =>
        {
            await _gate.Task.ConfigureAwait(false);
            return true;
        });
        await last();
    }
}
