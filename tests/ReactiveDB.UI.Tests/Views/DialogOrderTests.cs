// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.Input;
using ReactiveDB.UI.State;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Tests.Views;

/// <summary>Checks that a dialog which ends below another one leaves the keyboard to the newer one.</summary>
public sealed class DialogOrderTests
{
    /// <summary>Title and action of the older dialog.</summary>
    private const string Older = "Copy";

    /// <summary>Title and action of the newer dialog.</summary>
    private const string Newer = "Connect";

    /// <summary>Text that is typed before the older dialog ends.</summary>
    private const string Folder = "C:/Ada";

    /// <summary>Text that is typed after the older dialog has ended.</summary>
    private const string Name = "/ada.rdblink";

    /// <summary>The user goes on typing in the second field of a newer dialog while the action of an older one ends, whether it succeeds or not.</summary>
    /// <param name="succeeds">Whether the action succeeds, so that the older dialog closes.</param>
    /// <param name="hasPlace">Whether a control had the keyboard before the older dialog.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(true, true)]
    [Arguments(true, false)]
    [Arguments(false, true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task EndOfAnActionTakesNoKeys(bool succeeds, bool hasPlace) => Interface.RunAsync(async view =>
    {
        var dialogs = view.Shell.Dialogs;
        Interface.ClearFocus(view);
        await Assert.That(!hasPlace || FocusFinder.Focus(view.Shell.Explorer)).IsTrue();
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var field = new TextBox();
        var older = dialogs.ShowAsync(Older, field, Older, (_, _) => SubmitAsync(gate.Task, field), DialogOptions.Default);
        Interface.Press(view, PhysicalKey.Enter);
        await Interface.UntilAsync(() => dialogs.Running.Count != 0);
        var (newer, box) = Show(dialogs);
        Interface.Type(view, Folder);
        if (succeeds)
        {
            gate.SetResult();
        }
        else
        {
            gate.SetException(new InputException("The name is taken."));
        }

        await Interface.UntilAsync(() => dialogs.Running.Count == 0 && older.IsCompleted == succeeds);
        Interface.Type(view, Name);
        await Assert.That(box.Text).IsEqualTo(Folder + Name);
        await Interface.SubmitAsync(dialogs);
        await Assert.That(await newer).IsTrue();
        if (!succeeds)
        {
            Interface.Press(view, PhysicalKey.Escape);
        }

        await Assert.That(await older).IsEqualTo(succeeds);
    });

    /// <summary>A dialog that opens before the canceled one has disappeared keeps the keyboard, and returns it afterwards to where it was before both.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ClosingDialogTakesNoKeys() => Interface.RunAsync(static async view =>
    {
        var dialogs = view.Shell.Dialogs;
        await Assert.That(FocusFinder.Focus(view.Shell.Explorer)).IsTrue();
        var place = Interface.Focused(view);
        var older = dialogs.ShowAsync(Older, new TextBox(), Older, static (_, _) => Task.CompletedTask, DialogOptions.Default);

        // The canceled dialog leaves the window with the next work of the interface, which runs while the user types.
        dialogs.Dismiss();
        var (newer, box) = Show(dialogs);
        Interface.Type(view, Folder);
        await Interface.UntilAsync(() => older.IsCompleted);
        Interface.Type(view, Name);
        await Assert.That(box.Text).IsEqualTo(Folder + Name);
        await Interface.SubmitAsync(dialogs);
        await Assert.That(await newer).IsTrue();
        await Assert.That(await older).IsFalse();
        await Assert.That(Interface.Focused(view)).IsSameReferenceAs(place);
    });

    /// <summary>Opens the newer dialog, and moves the keyboard to its second field.</summary>
    /// <param name="dialogs">Dialogs of the window.</param>
    /// <returns>The answer and the field.</returns>
    private static (Task<bool> Answer, TextBox Box) Show(DialogHost dialogs)
    {
        var box = new TextBox();
        var body = new StackPanel();
        body.Children.AddRange([new ComboBox { ItemsSource = new[] { Folder } }, box]);
        var answer = dialogs.ShowAsync(Newer, body, Newer, static (_, _) => Task.CompletedTask, DialogOptions.Default);
        Interface.Focus(box);
        return (answer, box);
    }

    /// <summary>Waits for the end of an action, and asks for the keyboard after a failure, as a form does for the marked field.</summary>
    /// <param name="action">Action.</param>
    /// <param name="field">Field to correct.</param>
    /// <returns>Completion of the action.</returns>
    private static async Task SubmitAsync(Task action, TextBox field)
    {
        try
        {
            await action;
        }
        catch (InputException)
        {
            Avalonia.Threading.Dispatcher.UIThread.Post(static box => ((TextBox)box!).Focus(), field, Avalonia.Threading.DispatcherPriority.Input);
            throw;
        }
    }
}
