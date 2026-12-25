// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Input;
using ReactiveDB.UI.State;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Tests.Views;

/// <summary>Checks what keys do while the action of a dialog runs, and after the dialog was closed.</summary>
public sealed class DialogActionTests
{
    /// <summary>Title and action of the dialogs.</summary>
    private const string Import = "Import";

    /// <summary>The Enter key that starts an action does not cancel it when it is pressed twice. The next other key gives the closing button its key back.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task SecondEnterKeepsTheAction() => Interface.RunAsync(static async view =>
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        List<CancellationToken> started = [];
        var answer = Show(view, token =>
        {
            started.Add(token);
            return gate.Task.WaitAsync(token);
        });
        Interface.Press(view, PhysicalKey.Enter);
        Interface.Press(view, PhysicalKey.Enter);
        Interface.Press(view, PhysicalKey.Enter, RawInputModifiers.Control);
        await Assert.That(started is [{ IsCancellationRequested: false }]).IsTrue();
        Interface.Press(view, PhysicalKey.Tab);
        Interface.Press(view, PhysicalKey.Enter);
        await Assert.That(started is [{ IsCancellationRequested: true }]).IsTrue();
        await Assert.That(answer.IsCompleted).IsFalse();
        Interface.Press(view, PhysicalKey.Escape);
        await Assert.That(await answer).IsFalse();
    });

    /// <summary>A dialog that was closed before its action has ended returns what the action has done, and the window can be used meanwhile.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ClosedDialogReturnsWhatWasDone() => Interface.RunAsync(static async view =>
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var answer = Show(view, _ => gate.Task);
        await CloseAsync(view);
        await Assert.That(answer.IsCompleted).IsFalse();
        gate.SetResult();
        await Assert.That(await answer).IsTrue();
        await Assert.That(view.Shell.Dialogs.Running).IsEmpty();
    });

    /// <summary>What an action has left behind is reported in the status bar when its dialog was closed before.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ClosedDialogReportsItsFailure() => Interface.RunAsync(static async view =>
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var answer = Show(view, _ => gate.Task);
        await CloseAsync(view);
        gate.SetException(new InputException("The incomplete table could not be removed."));
        await Assert.That(await answer).IsFalse();
        await Interface.ReportsAsync(view.Shell.Work, "The incomplete table could not be removed.");
    });

    /// <summary>A question that follows work in the background is not answered by the keys of a user who is still typing.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task LateQuestionIgnoresTyping() => Interface.RunAsync(static async view =>
    {
        const string question = "2 files could not be downloaded";
        const string text = "The other files are complete.";
        const string open = "Open the other files";
        var dialogs = view.Shell.Dialogs;
        var answer = dialogs.ConfirmAsync(question, text, open, isLate: true);
        Interface.Press(view, PhysicalKey.Enter);
        Interface.Press(view, PhysicalKey.Space);
        Interface.Press(view, PhysicalKey.Enter, RawInputModifiers.Control);
        Interface.Press(view, PhysicalKey.Escape);
        await Assert.That(answer.IsCompleted).IsFalse();
        await Assert.That(dialogs.IsOpen).IsTrue();
        Interface.Press(view, PhysicalKey.Tab);
        await Assert.That(Interface.NameOf((Avalonia.Controls.Button)Interface.Focused(view)!)).IsEqualTo(open);
        Interface.Press(view, PhysicalKey.Enter);
        await Assert.That(await answer).IsTrue();

        answer = dialogs.ConfirmAsync(question, text, open, isLate: true);
        Interface.Press(view, PhysicalKey.Escape);
        Interface.Press(view, PhysicalKey.Escape);
        await Assert.That(await answer).IsFalse();
    });

    /// <summary>Shows a dialog with an action.</summary>
    /// <param name="view">Main view.</param>
    /// <param name="action">Action.</param>
    /// <returns>Whether the action succeeded.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static Task<bool> Show(MainView view, Func<CancellationToken, Task> action) =>
        view.Shell.Dialogs.ShowAsync(Import, Build.Text("Rows of a file."), Import, (_, token) => action(token), DialogOptions.Default);

    /// <summary>Starts the action of a dialog and closes the dialog, although the action does not stop.</summary>
    /// <param name="view">Main view.</param>
    /// <returns>Completion when the dialog has disappeared.</returns>
    private static async Task CloseAsync(MainView view)
    {
        Interface.Press(view, PhysicalKey.Enter);
        Interface.Press(view, PhysicalKey.Escape);
        await Assert.That(view.Shell.Dialogs.IsOpen).IsTrue();
        Interface.Press(view, PhysicalKey.Escape);
        await Interface.UntilAsync(() => !view.Shell.Dialogs.IsOpen);
    }
}
