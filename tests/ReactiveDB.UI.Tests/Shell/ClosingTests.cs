// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.Input;
using ReactiveDB.UI.Tests.Features.Transfer;
using ReactiveDB.UI.Tests.Views;
using ReactiveDB.UI.Views;
using ReactiveUI.Primitives;

namespace ReactiveDB.UI.Tests.Shell;

/// <summary>Checks that closing ends everything that is open, whatever goes wrong on the way.</summary>
public sealed class ClosingTests
{
    /// <summary>Name of the source that closes without a problem.</summary>
    private const string Good = "good";

    /// <summary>Operation that only reads.</summary>
    private const string Counting = "Counting rows";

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

    /// <summary>One question names everything that is running and would be lost, in the background and in a dialog. Everything continues when the window stays open.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ClosingAsksOnceAboutRunningWork() => Interface.RunAsync(static async view =>
    {
        const string stop = "Stop and close";
        const string copyLoss = "The new tables are removed again.";
        const string importLoss = "None of the rows is stored.";
        var shell = view.Shell;
        var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var copying = shell.Work.RunAsync(new("Copying 3 tables") { Loss = copyLoss }, (_, token) => gate.Task.WaitAsync(token));
        var reading = shell.Work.RunAsync(Counting, gate.Task.WaitAsync);
        var importing = shell.Dialogs.ShowAsync("Import orders", Build.Text("Rows of a file."), "Import", (_, token) => gate.Task.WaitAsync(token), new() { Loss = importLoss });
        Interface.Press(view, PhysicalKey.Enter);
        await Assert.That(shell.Dialogs.Running.Count).IsEqualTo(1);

        var closing = shell.CanCloseAsync();
        await Assert.That(FormKeys.Shows(view, "Stop 2 running operations?")).IsTrue();
        await Assert.That(FormKeys.Shows(view, $"Copying 3 tables: {copyLoss}\nImport orders: {importLoss}")).IsTrue();
        await Assert.That(FormKeys.Shows(view, Counting)).IsFalse();

        // The keyboard starts on Cancel.
        Interface.Press(view, PhysicalKey.Enter);
        await Assert.That(await closing).IsFalse();
        await Assert.That(shell.Work.Items.Value is [_, _] && shell.Dialogs.Running is [_]).IsTrue();

        closing = shell.CanCloseAsync();
        Interface.Click(shell.Dialogs, stop);
        await Assert.That(await closing).IsTrue();
        await shell.DisposeAsync();
        await Assert.That((await copying).Succeeded || (await reading).Succeeded || await importing).IsFalse();
    });

    /// <summary>Work that only reads for the display is stopped without a question.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ClosingDoesNotAskAboutReading() => Interface.RunAsync(static async view =>
    {
        var shell = view.Shell;
        var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var reading = shell.Work.RunAsync(Counting, gate.Task.WaitAsync);
        var closing = shell.CanCloseAsync();
        await Assert.That(shell.Dialogs.IsOpen).IsFalse();
        await Assert.That(await closing).IsTrue();
        await shell.DisposeAsync();
        await Assert.That((await reading).Succeeded).IsFalse();
    });

    /// <summary>Work that the user has canceled already is not asked about again while it still ends.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ClosingDoesNotAskAboutCanceledWork() => Interface.RunAsync(static async view =>
    {
        var shell = view.Shell;
        var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var exporting = shell.Work.RunAsync(new("Exporting orders") { Loss = "No file is written." }, (_, _) => gate.Task);
        shell.Work.Items.Value[0].Cancel();
        await Assert.That(shell.Work.Items.Value.Count).IsEqualTo(1);
        var closing = shell.CanCloseAsync();
        await Assert.That(shell.Dialogs.IsOpen).IsFalse();
        await Assert.That(await closing).IsTrue();
        gate.SetResult(true);
        _ = await exporting;
    });

    /// <summary>A source stays open while an operation reads it, and other changes of the source are still possible.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ReadSourceStaysOpen() => Interface.RunAsync(static async view =>
    {
        var shell = view.Shell;
        var session = new FakeSession(Good);
        await shell.Sources.AddAsync(session, null);
        var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var exporting = shell.Work.RunAsync(new("Exporting orders") { Uses = session }, (_, token) => gate.Task.WaitAsync(token));
        await Assert.That(await shell.Sources.CloseAsync(session)).IsFalse();
        await Assert.That(shell.Work.Latest.Value.Text).Contains("good is in use. Wait until this finishes, or cancel it: Exporting orders");
        await Assert.That((await shell.Work.RunAsync(new("Saving", session), static (_, _) => Task.FromResult(true))).Succeeded).IsTrue();
        gate.SetResult(true);
        await Assert.That((await exporting).Succeeded).IsTrue();
        await Assert.That(await shell.Sources.CloseAsync(session)).IsTrue();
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
        await Interface.ReportsAsync(view.Shell.Work, "The source does not answer.");
        page.Doubt = null;
        window.Close();
        await Interface.UntilAsync(() => !window.IsVisible);
        await Assert.That(page.IsDisposed).IsTrue();
    });
}
