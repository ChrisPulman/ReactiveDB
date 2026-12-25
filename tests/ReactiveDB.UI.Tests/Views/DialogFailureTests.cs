// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;
using ReactiveDB.UI.Tests.Features.Transfer;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Tests.Views;

/// <summary>Checks the message that a dialog shows after its answer was refused.</summary>
public sealed class DialogFailureTests
{
    /// <summary>Button that closes the dialog.</summary>
    private const string Cancel = "Cancel";

    /// <summary>Title and action of a dialog.</summary>
    private const string Title = "Copy";

    /// <summary>Failure of the action.</summary>
    private const string Problem = "The connection was lost.";

    /// <summary>Message that follows a dialog.</summary>
    private const string Report = "3 rows were left out.";

    /// <summary>Whoever presses Enter again while the action runs does not close the message that follows it unseen, and closes it later.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ImpatientEnterClosesNoMessage() => Interface.RunAsync(static async view =>
    {
        var dialogs = view.Shell.Dialogs;
        dialogs.ReactionTime = TimeSpan.FromHours(1);
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var showing = ReportAsync(dialogs, gate.Task);
        Interface.Press(view, PhysicalKey.Enter);
        await Interface.UntilAsync(() => dialogs.Running.Count != 0);
        Interface.Press(view, PhysicalKey.Enter);
        gate.SetResult();
        await Interface.UntilAsync(() => FormKeys.Shows(view, Report));
        Interface.Press(view, PhysicalKey.Enter);
        await Assert.That(Interface.Find<DialogLayer>(dialogs).Closed.IsCompleted).IsFalse();
        dialogs.ReactionTime = TimeSpan.Zero;
        Interface.Press(view, PhysicalKey.Enter);
        await showing;
    });

    /// <summary>An Enter key that is held down repeats itself, which does not close the message that follows the dialog.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task HeldEnterClosesNoMessage() => Interface.RunAsync(static async view =>
    {
        var dialogs = view.Shell.Dialogs;
        var window = TopLevel.GetTopLevel(view)!;
        var showing = ReportAsync(dialogs, Task.CompletedTask);
        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        await Interface.UntilAsync(() => FormKeys.Shows(view, Report));
        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        await Assert.That(Interface.Find<DialogLayer>(dialogs).Closed.IsCompleted).IsFalse();
        window.KeyReleaseQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        Interface.Press(view, PhysicalKey.Enter);
        await showing;
    });

    /// <summary>The message disappears when the user chooses another value, because it speaks about the earlier one.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ChoiceHidesFailure() => Interface.RunAsync(static async view =>
    {
        const string refusal = "Choose another table.";
        var spec = new FormSpec("Choose", "Use", [FormField.Choice("table", "Table", new("Customers", "customers"), new("Orders", "orders"))])
        {
            Submit = static (_, _, _) => Task.FromException(new InputException(refusal)),
        };
        var answer = FormDialog.ShowAsync(view.Shell, spec);
        Interface.Click(view.Shell.Dialogs, "Use");
        await Interface.UntilAsync(() => FormKeys.Shows(view, refusal));
        _ = Interface.Find<ComboBox>(view.Shell.Dialogs).Focus();
        Interface.Press(view, PhysicalKey.ArrowDown);
        await Assert.That(FormKeys.Shows(view, refusal)).IsFalse();
        Interface.Click(view.Shell.Dialogs, Cancel);
        await Assert.That(await answer).IsNull();
    });

    /// <summary>A click on Cancel closes the dialog although the action has failed between press and release.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task FailureKeepsTheHeldCancel() => Interface.RunAsync(static async view =>
    {
        var dialogs = view.Shell.Dialogs;
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var answer = dialogs.ShowAsync(Title, new TextBox(), Title, (_, _) => gate.Task, DialogOptions.Default);
        Interface.Press(view, PhysicalKey.Enter);
        var cancel = Interface.Find<Button>(dialogs, static button => Interface.NameOf(button) == Cancel);
        await Interface.UntilAsync(() => cancel.IsFocused);
        var held = HeldMouse.Press(cancel);
        gate.SetException(new IOException(Problem));
        await Interface.UntilAsync(() => FormKeys.Shows(view, Problem));
        held.Release();
        await Interface.UntilAsync(() => answer.IsCompleted);
        await Assert.That(await answer).IsFalse();
    });

    /// <summary>The Enter key closes the dialog when the user has moved to Cancel while the action ran, and does not start the action again.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task FailureKeepsTheChosenCancel() => Interface.RunAsync(static async view =>
    {
        var dialogs = view.Shell.Dialogs;
        var attempts = 0;
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var answer = dialogs.ShowAsync(
            Title,
            new TextBox(),
            Title,
            (_, _) =>
            {
                attempts++;
                return gate.Task;
            },
            DialogOptions.Default);
        Interface.Click(dialogs, Title);
        await Interface.UntilAsync(() => attempts == 1);
        Interface.Press(view, PhysicalKey.Tab);
        await Assert.That(Interface.NameOf((Button)Interface.Focused(view)!)).IsEqualTo(Cancel);
        gate.SetException(new IOException(Problem));
        await Interface.UntilAsync(() => FormKeys.Shows(view, Problem));
        await Interface.UntilAsync(() => Interface.Find<Button>(dialogs, static button => Interface.NameOf(button) == Title).IsEnabled);
        Interface.Press(view, PhysicalKey.Enter);
        await Interface.UntilAsync(() => answer.IsCompleted);
        await Assert.That(await answer).IsFalse();
        await Assert.That(attempts).IsEqualTo(1);
    });

    /// <summary>Shows a dialog with an action, and a message after it.</summary>
    /// <param name="dialogs">Dialogs.</param>
    /// <param name="action">Action.</param>
    /// <returns>Completion of the message.</returns>
    private static async Task ReportAsync(DialogHost dialogs, Task action)
    {
        _ = await dialogs.ShowAsync(Title, new TextBox(), Title, (_, _) => action, DialogOptions.Default);
        await dialogs.MessageAsync("Rows that were left out", Report);
    }
}
