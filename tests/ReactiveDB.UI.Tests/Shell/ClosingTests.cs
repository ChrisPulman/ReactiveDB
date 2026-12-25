// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using ReactiveDB.UI.Tests.Views;
using ReactiveUI.Primitives;

namespace ReactiveDB.UI.Tests.Shell;

/// <summary>Checks that closing ends everything that is open, whatever goes wrong on the way.</summary>
public sealed class ClosingTests
{
    /// <summary>Name of the source that closes without a problem.</summary>
    private const string Good = "good";

    /// <summary>Time that an operation needs to remove what it left.</summary>
    private static readonly TimeSpan CleaningTime = TimeSpan.FromMilliseconds(200);

    /// <summary>A source that cannot be closed does not keep the others and the services open.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task FailingSourceKeepsNothingOpen() => Interface.RunAsync(static async view =>
    {
        var shell = view.Shell;
        var (good, owned) = (new FakeSession(Good), new FakeSession("service"));
        await shell.Sources.AddAsync(new FakeSession("bad") { Failure = new IOException("The disk is full.") }, null);
        await shell.Sources.AddAsync(good, null);
        shell.Owned.Insert(0, new FakeSession("list") { Failure = new IOException("The disk is full.") });
        shell.Owned.Add(owned);
        await shell.DisposeAsync();
        await Assert.That(good.IsDisposed).IsTrue();
        await Assert.That(owned.IsDisposed).IsTrue();
    });

    /// <summary>A source that finishes opening while the window closes is closed as well.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task LateSourceIsClosed() => Interface.RunAsync(static async view =>
    {
        var shell = view.Shell;
        var late = new FakeSession("late");
        await shell.Sources.AddAsync(new FakeSession(Good), null);
        Task? opening = null;
        using var closing = shell.Sources.Removed.Subscribe(_ => opening ??= shell.Sources.AddAsync(late, null));
        await shell.DisposeAsync();
        await Assert.That(opening).IsNotNull();
        await Assert.That(late.IsDisposed).IsTrue();
    });

    /// <summary>A page that fails while it closes does not keep its source open, and the problem is shown.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task FailingPageDoesNotKeepItsSource() => Interface.RunAsync(static async view =>
    {
        var shell = view.Shell;
        var session = new FakeSession(Good);
        await shell.Sources.AddAsync(session, null);
        _ = shell.Pages.Open("page", () => new FakePage("page", session) { Failure = new InvalidOperationException("The page is broken.") });
        await Assert.That(await shell.Sources.CloseAsync(session)).IsTrue();
        await Assert.That(session.IsDisposed).IsTrue();
        await Assert.That(shell.Work.Latest.Value.Text).Contains("The page is broken.");
    });

    /// <summary>Operations remove what they left before the application ends.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task OperationsCleanUpBeforeTheEnd() => Interface.RunAsync(static async view =>
    {
        var isClean = false;
        var work = view.Shell.Work.RunAsync("Exporting", async token =>
        {
            try
            {
                await Task.Delay(Timeout.Infinite, token);
            }
            finally
            {
                await Task.Delay(CleaningTime, CancellationToken.None);
                Volatile.Write(ref isClean, true);
            }

            return true;
        });
        await view.Shell.DisposeAsync();
        await Assert.That(Volatile.Read(ref isClean)).IsTrue();
        _ = await work;
    });

    /// <summary>The window can still be closed after a question before closing has failed.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task FailingQuestionLeavesTheWindowUsable() => Interface.RunAsync(static async view =>
    {
        var window = (Window)TopLevel.GetTopLevel(view)!;
        var page = new FakePage("page") { Doubt = new InvalidOperationException("The source does not answer.") };
        _ = view.Shell.Pages.Open("page", () => page);
        window.Close();
        await Interface.UntilAsync(() => page.Questions == 1);
        await Assert.That(window.IsVisible).IsTrue();
        await Assert.That(view.Shell.IsClosing).IsFalse();
        await Assert.That(view.Shell.Work.Latest.Value.Text).Contains("The source does not answer.");
        page.Doubt = null;
        window.Close();
        await Interface.UntilAsync(() => !window.IsVisible);
        await Assert.That(page.IsDisposed).IsTrue();
    });
}
