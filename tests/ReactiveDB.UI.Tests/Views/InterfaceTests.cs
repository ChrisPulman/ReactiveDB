// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.Threading;
using ReactiveDB.UI.Tests.Shell;

namespace ReactiveDB.UI.Tests.Views;

/// <summary>Checks how the headless interface observes queued updates.</summary>
public sealed class InterfaceTests
{
    /// <summary>A condition is evaluated against the state after queued changes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task WaitObservesQueuedUpdates() => Interface.RunAsync(async view =>
    {
        var button = new Button { IsEnabled = false };
        Dispatcher.UIThread.Post(static state => ((Button)state!).IsEnabled = true, button);
        var enabledOnFirstCheck = false;
        await Interface.UntilAsync(() =>
        {
            enabledOnFirstCheck = button.IsEnabled;
            return true;
        });

        await Assert.That(enabledOnFirstCheck).IsTrue();
    });

    /// <summary>The click waits for a hidden, disabled button to become usable.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ClickWaitsForTheButton() => Interface.RunAsync(async view =>
    {
        const string name = "Continue";
        var button = new Button { Content = name, IsVisible = false, IsEnabled = false };
        var clicks = 0;
        button.Click += (_, _) => clicks++;
        _ = view.Shell.Pages.Open(name, () => new FakePage(name) { Content = button });

        var click = Interface.ClickWhenReadyAsync(view, name);
        await Assert.That(click.IsCompleted).IsFalse();
        button.IsVisible = true;
        button.IsEnabled = true;
        await click;

        await Assert.That(clicks).IsEqualTo(1);
    });
}
