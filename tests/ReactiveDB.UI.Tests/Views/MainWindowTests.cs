// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using ReactiveDB.UI.State;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Tests.Views;

/// <summary>Tests the size with which the main window starts, and how it ends.</summary>
public sealed class MainWindowTests
{
    /// <summary>Part of the screen above the bar with the running programs.</summary>
    private static readonly Size Space = Size.Parse("1280,672");

    /// <summary>Title bar and borders of Windows.</summary>
    private static readonly Size Frame = Size.Parse("16,39");

    /// <summary>The window fits together with its title bar and borders on a laptop with 1920 x 1080 pixels and a scale of 150 %.</summary>
    /// <param name="width">Width of the previous run, or zero.</param>
    /// <param name="height">Height of the previous run, or zero.</param>
    /// <param name="expectedWidth">Width of the content.</param>
    /// <param name="expectedHeight">Height of the content.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0, 0, 1180, 633)]
    [Arguments(3000, 2000, 1264, 633)]
    [Arguments(900, 500, 900, 500)]
    public async Task StartsInsideTheScreen(double width, double height, double expectedWidth, double expectedHeight)
    {
        await Assert.That(MainWindow.SizeFor(new(width, height), Space, Frame)).IsEqualTo(new(expectedWidth, expectedHeight));
        await Assert.That(MainWindow.SizeFor(new(expectedWidth, expectedHeight), Size.Infinity, default)).IsEqualTo(new(expectedWidth, expectedHeight));
    }

    /// <summary>Another request to end the application while the window closes its sources is refused without an error, and the window still closes.</summary>
    /// <param name="requested">Whether a request has started the closing. Otherwise the user has closed the window.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task RefusesAnotherRequestWhileClosing(bool requested) => Interface.RunAsync(async main =>
    {
        await Assert.That(main.Shell.IsClosing).IsFalse();
        using var settings = new SettingsStore(null);
        using var lifetime = new ClassicDesktopStyleApplicationLifetime { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        SubscribeGlobalEvents(lifetime);

        // The end of the application would also end the thread that all tests share. This window prevents it.
        var ending = false;
        var other = new Window();
        other.Closing += (_, e) => e.Cancel = !ending;
        other.Show();
        var view = MainView.Create(settings);
        var window = MainWindow.Create(view);
        window.Guard(lifetime);
        var refused = new List<bool>();
        lifetime.ShutdownRequested += (_, e) => refused.Add(e.Cancel);
        var closed = false;
        window.Closed += (_, _) => closed = true;
        bool? accepted = null;
        var early = true;
        view.Shell.Owned.Add(new Disposal(() =>
        {
            early = closed;
            accepted = lifetime.TryShutdown();
        }));
        window.Show();
        if (requested)
        {
            _ = lifetime.TryShutdown();
        }
        else
        {
            window.Close();
        }

        await Interface.UntilAsync(() => closed);
        await Assert.That(early).IsFalse();
        await Assert.That(accepted).IsFalse();
        await Assert.That(refused.Count).IsEqualTo(requested ? 1 + 1 : 1);
        await Assert.That(refused[^1]).IsTrue();
        await Assert.That(refused[0]).IsNotEqualTo(requested);

        // After the window has closed, nothing refuses the end of the application.
        _ = lifetime.TryShutdown();
        await Assert.That(refused[^1]).IsFalse();
        ending = true;
        other.Close();
    });

    /// <summary>Lets a lifetime know the windows, as the start of the application does.</summary>
    /// <param name="lifetime">Lifetime.</param>
    [UnsafeAccessor(UnsafeAccessorKind.Method)]
    private static extern void SubscribeGlobalEvents(ClassicDesktopStyleApplicationLifetime lifetime);

    /// <summary>Acts while the window closes its sources.</summary>
    /// <param name="action">Action.</param>
    private sealed class Disposal(Action action) : IAsyncDisposable
    {
        /// <inheritdoc/>
        public ValueTask DisposeAsync()
        {
            action();
            return ValueTask.CompletedTask;
        }
    }
}
