// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;
using ReactiveDB.UI.Tests.Shell;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Tests.Views;

/// <summary>Checks dialogs with real keys.</summary>
public sealed class DialogTests
{
    /// <summary>Name that must be typed.</summary>
    private const string Name = "customers";

    /// <summary>Name of the button that removes the table.</summary>
    private const string Drop = "Drop table";

    /// <summary>Characters of a name that is wider than a dialog.</summary>
    private const int LongName = 200;

    /// <summary>Action with a name that contains an underscore.</summary>
    private const string DropLines = "Delete order_lines";

    /// <summary>Title of a dialog with fields.</summary>
    private const string Title = "Choose";

    /// <summary>Tab stops before the checks give up.</summary>
    private const int ManySteps = 12;

    /// <summary>A question that destroys data starts on Cancel, and the action needs the typed name.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task DangerousActionNeedsName() => Interface.RunAsync(static async view =>
    {
        var dialogs = view.Shell.Dialogs;
        var answer = dialogs.ConfirmAsync("Drop customers?", "The table and its 400 rows are removed.", Drop, true, Name);
        var drop = Interface.Find<Button>(dialogs, static button => Interface.NameOf(button) == Drop);
        await Assert.That(drop.IsEnabled).IsFalse();
        Interface.Press(view, PhysicalKey.Enter);
        await Assert.That(answer.IsCompleted).IsFalse();
        Interface.Type(view, Name);
        await Assert.That(drop.IsEnabled).IsTrue();
        Interface.Press(view, PhysicalKey.Enter);
        await Assert.That(await answer).IsTrue();
    });

    /// <summary>A question without a typed name starts on Cancel, so that Enter by accident changes nothing.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task DangerousActionStartsOnCancel() => Interface.RunAsync(static async view =>
    {
        var answer = view.Shell.Dialogs.ConfirmAsync("Discard memory 1?", "It is not saved.", "Discard memory 1", true);
        Interface.Press(view, PhysicalKey.Enter);
        await Assert.That(await answer).IsFalse();

        // The key that runs a script must not answer the question about that script when it is pressed twice.
        answer = view.Shell.Dialogs.ConfirmAsync("Discard memory 1?", "It is not saved.", "Discard memory 1", true);
        Interface.Press(view, PhysicalKey.Enter, RawInputModifiers.Control);
        await Assert.That(await answer).IsFalse();
    });

    /// <summary>A long name in the action is cut, so that both buttons stay inside the dialog.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task LongActionStaysInside() => Interface.RunAsync(static async view =>
    {
        var dialogs = view.Shell.Dialogs;
        var action = $"Remove {new string('x', LongName)}";
        var answer = dialogs.ConfirmAsync("Remove it?", "Nothing else changes.", action, true);
        dialogs.UpdateLayout();
        var card = Interface.Find<Border>(dialogs, static border => border.MaxWidth is > 0 and < double.PositiveInfinity);
        var cancel = Interface.Find<Button>(dialogs, static button => Interface.NameOf(button) == "Cancel");
        var primary = Interface.Find<Button>(dialogs, button => Interface.NameOf(button) == action);
        await Assert.That(cancel.TranslatePoint(new(cancel.Bounds.Width, 0), card)!.Value.X).IsLessThan(card.Bounds.Width);
        await Assert.That(primary.TranslatePoint(default, card)!.Value.X).IsGreaterThan(0);
        Interface.Click(dialogs, action);
        await Assert.That(await answer).IsTrue();
    });

    /// <summary>An underscore in the name of a table is visible on the button, and is not taken as the mark of an access key.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ActionShowsUnderscores() => Interface.RunAsync(static async view =>
    {
        var dialogs = view.Shell.Dialogs;
        var answer = dialogs.ConfirmAsync("Delete it?", "The table is removed.", DropLines, true);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        var button = Interface.Find<Button>(dialogs, static button => Interface.NameOf(button) == DropLines);
        var line = Interface.Find<TextBlock>(button, static _ => true).TextLayout.TextLines[0];

        // The end of the paragraph counts as one letter.
        await Assert.That(line.Length - 1).IsEqualTo(DropLines.Length);
        Interface.Press(view, PhysicalKey.Escape);
        await Assert.That(await answer).IsFalse();
    });

    /// <summary>The Enter key answers a harmless question, because the keyboard starts on its action.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task HarmlessActionStartsOnAction() => Interface.RunAsync(static async view =>
    {
        var answer = view.Shell.Dialogs.ConfirmAsync("Copy the names?", "Nothing is changed.", "Copy");
        await Assert.That(Interface.NameOf((Button)Interface.Focused(view)!)).IsEqualTo("Copy");
        Interface.Press(view, PhysicalKey.Enter);
        await Assert.That(await answer).IsTrue();
    });

    /// <summary>The Enter key applies a dialog from a check box too. Only the Space key changes the check box.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task EnterAppliesFromCheckBoxes() => Interface.RunAsync(static async view =>
    {
        var answer = FormDialog.ShowAsync(view.Shell, new(Title, "Use", [FormField.Check(Name, "Keep a copy")]));
        await Assert.That(Interface.Focused(view)).IsTypeOf<CheckBox>();
        Interface.Press(view, PhysicalKey.Space);
        Interface.Press(view, PhysicalKey.Enter);
        await Interface.UntilAsync(() => answer.IsCompleted);
        await Assert.That((await answer)!.Flag(Name)).IsTrue();
    });

    /// <summary>Escape closes an open list of a dialog first, so that the other answers are not lost.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task EscapeClosesListFirst() => Interface.RunAsync(static async view =>
    {
        var answer = FormDialog.ShowAsync(view.Shell, new(Title, "Use", [FormField.Choice(Name, "Table", new(Name, Name), new("Orders", "orders"))]));
        Interface.Press(view, PhysicalKey.Enter);
        var box = Interface.Find<ComboBox>(view.Shell.Dialogs);
        await Assert.That(box.IsDropDownOpen).IsTrue();
        Interface.Press(view, PhysicalKey.Escape);
        await Assert.That(box.IsDropDownOpen).IsFalse();
        await Assert.That(answer.IsCompleted).IsFalse();
        await Assert.That(FocusFinder.IsWithin(box)).IsTrue();

        // The arrow keys choose in the open list, and Escape without a list closes the dialog.
        Interface.Press(view, PhysicalKey.Enter);
        Interface.Press(view, PhysicalKey.ArrowDown);
        Interface.Press(view, PhysicalKey.Enter);
        await Assert.That((box.SelectedIndex, box.IsDropDownOpen)).IsEqualTo((1, false));
        Interface.Press(view, PhysicalKey.Escape);
        await Assert.That(await answer).IsNull();
    });

    /// <summary>The arrow keys and Enter choose in the open list of a field that also accepts typing, and the dialog stays open.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task KeysChooseInAnOpenListWithTyping() => Interface.RunAsync(static async view =>
    {
        var field = FormField.EditableChoice(Name, "Type", new("integer", "integer"), new("text", "text"), new("date", "date"));
        var answer = FormDialog.ShowAsync(view.Shell, new(Title, "Use", [field]));
        var box = Interface.Find<ComboBox>(view.Shell.Dialogs);
        box.IsDropDownOpen = true;
        Interface.Press(view, PhysicalKey.ArrowDown);
        Interface.Press(view, PhysicalKey.PageDown);
        Interface.Press(view, PhysicalKey.ArrowUp);
        await Assert.That((box.Text, box.IsDropDownOpen)).IsEqualTo(("text", true));
        Interface.Press(view, PhysicalKey.Enter);
        await Assert.That(box.IsDropDownOpen).IsFalse();
        await Assert.That(answer.IsCompleted).IsFalse();
        Interface.Press(view, PhysicalKey.Enter);
        await Assert.That((await answer)!.Text(Name)).IsEqualTo("text");
    });

    /// <summary>Text that can only be copied does not take the keyboard from the action, and Ctrl+Enter runs the action from a text with several lines.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task KeyboardStartsOnActionBelowText() => Interface.RunAsync(static async view =>
    {
        var dialogs = view.Shell.Dialogs;
        var answer = dialogs.ShowAsync("Run?", new SelectableTextBlock { Text = "SELECT 1" }, "Run", static _ => Task.CompletedTask);
        await Assert.That(Interface.NameOf((Button)Interface.Focused(view)!)).IsEqualTo("Run");
        Interface.Press(view, PhysicalKey.Enter);
        await Assert.That(await answer).IsTrue();

        var text = new TextBox { AcceptsReturn = true };
        answer = dialogs.ShowAsync("Query", text, "Run", static _ => Task.CompletedTask);
        Interface.Type(view, Name);
        Interface.Press(view, PhysicalKey.Enter, RawInputModifiers.Control);
        await Assert.That(await answer).IsTrue();
        await Assert.That(text.Text).IsEqualTo(Name);
    });

    /// <summary>A failure belongs to the text that was refused and disappears while the text is corrected.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task FailureLeavesWithItsText() => Interface.RunAsync(static async view =>
    {
        var dialogs = view.Shell.Dialogs;
        var input = new TextBox();
        var closed = dialogs.ShowAsync("Value", input, "Use", static _ => throw new InputException("Not a value."));
        Interface.Type(view, Name);
        Interface.Press(view, PhysicalKey.Enter);
        var failure = Interface.Find<SelectableTextBlock>(dialogs);
        await Interface.UntilAsync(() => failure is { IsEffectivelyVisible: true, Text: "Not a value." });
        Interface.Type(view, Name);
        await Interface.UntilAsync(() => !failure.IsEffectivelyVisible);
        Interface.Press(view, PhysicalKey.Escape);
        await Assert.That(await closed).IsFalse();
    });

    /// <summary>Tab stays inside the dialog, and the keyboard returns to its place afterwards.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task KeyboardStaysInsideAndReturns() => Interface.RunAsync(static async view =>
    {
        var page = view.Shell.Pages.Open(Name, static () => new FakePage(Name));
        var closed = view.Shell.Dialogs.MessageAsync("Note", "Something to read.");
        var layer = Interface.Find<DialogLayer>(view);
        for (var step = 0; step < ManySteps; step++)
        {
            Interface.Press(view, PhysicalKey.Tab);
            await Assert.That(Avalonia.VisualTree.VisualExtensions.IsVisualAncestorOf(layer, Interface.Focused(view)!)).IsTrue();
        }

        Interface.ClearFocus(view);
        Interface.Press(view, PhysicalKey.Escape);
        await closed;
        await Assert.That(Interface.Focused(view)).IsSameReferenceAs(page.View);
    });

    /// <summary>A page behind a dialog that asks for the keyboard, for example when its rows arrive, does not get it.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task PagesCannotTakeTheKeyboard() => Interface.RunAsync(static async view =>
    {
        var page = view.Shell.Pages.Open(Name, static () => new FakePage(Name));
        var answer = view.Shell.Dialogs.ConfirmAsync("Drop customers?", "The table is removed.", Drop);
        Interface.Press(view, PhysicalKey.Tab);
        var before = Interface.Focused(view);
        page.Focus();
        await Assert.That(Interface.Focused(view)).IsSameReferenceAs(before);
        await Assert.That(Avalonia.VisualTree.VisualExtensions.IsVisualAncestorOf(Interface.Find<DialogLayer>(view), before!)).IsTrue();
        Interface.Press(view, PhysicalKey.Escape);
        await Assert.That(await answer).IsFalse();
        await Assert.That(Interface.Focused(view)).IsSameReferenceAs(page.View);
    });

    /// <summary>The content behind a dialog ignores the mouse at once, so that the second click of a double click opens no second dialog.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ContentIgnoresTheMouseBehindADialog() => Interface.RunAsync(static async view =>
    {
        var content = Interface.Find<ShellBar>(view).Parent as InputElement;
        await Assert.That(content!.IsHitTestVisible).IsTrue();
        var closed = view.Shell.Dialogs.MessageAsync("Note", "Something to read.");
        await Assert.That(content.IsHitTestVisible).IsFalse();
        Interface.Press(view, PhysicalKey.Escape);
        await closed;
        await Assert.That(content.IsHitTestVisible).IsTrue();
    });

    /// <summary>A dialog can ask a question before it finishes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task DialogAsksFromDialog() => Interface.RunAsync(static async view =>
    {
        var dialogs = view.Shell.Dialogs;
        var answered = false;
        var outer = dialogs.ShowAsync("Outer", new TextBox(), "Continue", async _ => answered = await dialogs.ConfirmAsync("Sure?", "Really.", "Yes"));
        Interface.Press(view, PhysicalKey.Enter);
        await Interface.UntilAsync(() => HasButton("Yes"));
        Interface.Click(dialogs, "Yes");
        await Assert.That(await outer).IsTrue();
        await Assert.That(answered).IsTrue();
        await Assert.That(dialogs.IsOpen).IsFalse();

        bool HasButton(string name)
        {
            foreach (var visual in Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(dialogs))
            {
                if (visual is Button button && Interface.NameOf(button) == name)
                {
                    return true;
                }
            }

            return false;
        }
    });

    /// <summary>Errors stay inside the dialog, a running action can be canceled, and the action can be repeated.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ActionReportsInside() => Interface.RunAsync(static async view =>
    {
        var dialogs = view.Shell.Dialogs;
        var attempts = 0;
        var outer = dialogs.ShowAsync("Copy", new TextBox(), "Copy", RunAsync, DialogOptions.Default);
        Interface.Press(view, PhysicalKey.Enter);
        await Interface.UntilAsync(() => Failure().Text is { Length: > 0 });
        await Assert.That(Failure().Text).Contains("No space");
        Interface.Press(view, PhysicalKey.Enter);
        await Interface.UntilAsync(() => Interface.Find<ProgressBar>(dialogs).IsEffectivelyVisible);
        await Interface.UntilAsync(() => HasActivity("Copying rows"));
        Interface.Press(view, PhysicalKey.Escape);
        await Interface.UntilAsync(() => Failure().Text == "Canceled.");
        await Assert.That(outer.IsCompleted).IsFalse();
        Interface.Press(view, PhysicalKey.Enter);
        await Assert.That(await outer).IsTrue();

        SelectableTextBlock Failure() => Interface.Find<SelectableTextBlock>(dialogs);

        bool HasActivity(string text)
        {
            foreach (var visual in Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(dialogs))
            {
                if (visual is TextBlock block && block.Text?.StartsWith(text, StringComparison.Ordinal) is true)
                {
                    return true;
                }
            }

            return false;
        }

        async Task RunAsync(IProgress<WorkProgress> progress, CancellationToken token)
        {
            attempts++;
            if (attempts == 1)
            {
                throw new IOException("No space left.");
            }

            if (Failure().Text is "Canceled.")
            {
                return;
            }

            progress.Report(new("Copying rows"));
            await Task.Delay(Timeout.Infinite, token);
        }
    });

    /// <summary>The source picker and other panels close with Escape and return nothing.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task PickerCanBeCanceled() => Interface.RunAsync(static async view =>
    {
        var choice = SourcePicker.ChooseAsync(view.Shell, "Import…", [new FakeSession("one"), new FakeSession("two")]);
        await Assert.That(Interface.Find<PaletteView>(view).Shown.Count).IsNotEqualTo(0);
        Interface.Press(view, PhysicalKey.Escape);
        await Assert.That(await choice).IsNull();
    });

    /// <summary>The Enter key accepts a source also after the keyboard moved into the list.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task PickerListAcceptsEnter() => Interface.RunAsync(static async view =>
    {
        var second = new FakeSession("two");
        var choice = SourcePicker.ChooseAsync(view.Shell, "Import…", [new FakeSession("one"), second]);
        Interface.Press(view, PhysicalKey.ArrowDown);
        Interface.Press(view, PhysicalKey.Tab);
        Interface.Press(view, PhysicalKey.Enter);
        await Assert.That(await choice).IsSameReferenceAs(second);
    });
}
