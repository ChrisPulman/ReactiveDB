// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.Input;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.Tests.Features.Transfer;
using ReactiveDB.UI.Tests.Views;

namespace ReactiveDB.UI.Tests.Shell;

/// <summary>Checks how the parts of a form follow each other while the user works in it.</summary>
public sealed class FormChangeTests
{
    /// <summary>Text field.</summary>
    private const string Name = "name";

    /// <summary>Label of the text field.</summary>
    private const string NameLabel = "Table";

    /// <summary>Column field.</summary>
    private const string Columns = "columns";

    /// <summary>Label of the column field.</summary>
    private const string ColumnsLabel = "Columns";

    /// <summary>Primary button.</summary>
    private const string Create = "Create";

    /// <summary>Message of a dialog whose fields have problems.</summary>
    private const string Marked = "Correct the marked field.";

    /// <summary>First entered table.</summary>
    private const string Orders = "orders";

    /// <summary>Second entered table.</summary>
    private const string Stores = "stores";

    /// <summary>The message about a marked field goes away as soon as the field is right, whichever kind of field it is.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task CorrectionRemovesTheMessage() => Interface.RunAsync(static async view =>
    {
        var spec = new FormSpec("Key", Create, [FormField.Columns(Columns, ColumnsLabel, FormChoice.From("id", "city")) with { IsRequired = true }]);
        var shown = FormDialog.ShowAsync(view.Shell, spec);
        Interface.Click(view.Shell.Dialogs, Create);
        await Interface.UntilAsync(() => FormKeys.Shows(view, Marked));
        Interface.Press(view, PhysicalKey.Space);
        await Interface.UntilAsync(() => !FormKeys.Shows(view, Marked));
        Interface.Click(view.Shell.Dialogs, Create);
        await Assert.That(string.Join(' ', (await shown)!.Columns(Columns))).IsEqualTo("id");
    });

    /// <summary>A list of columns that is read again while the user works in it keeps its row, the choices and the keyboard.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ColumnsKeepTheKeyboard() => Interface.RunAsync(static async view =>
    {
        FormField[] fields = [FormField.Text(Name, NameLabel, Orders), FormField.Columns(Columns, ColumnsLabel) with { DependsOn = [Name], Load = static (values, _) => LoadAsync(values) }];
        var shown = FormDialog.ShowAsync(view.Shell, new("Key", Create, fields));
        var list = Interface.Find<ListBox>(view.Shell.Dialogs);
        await Interface.UntilAsync(() => list.ItemCount == 1 + 1);
        list.SelectedIndex = 1;
        Interface.Focus(list.ContainerFromIndex(1)!);
        Interface.Find<TextBox>(view.Shell.Dialogs, static box => Avalonia.Automation.AutomationProperties.GetName(box) == NameLabel).Text = Stores;
        await Interface.UntilAsync(() => list.ItemCount == 1 + 1 + 1);
        await Assert.That(list.SelectedIndex).IsEqualTo(1);
        await Assert.That(Interface.Focused(view)).IsTypeOf<ListBoxItem>();
        Interface.Press(view, PhysicalKey.Space);
        Interface.Click(view.Shell.Dialogs, Create);
        await Assert.That(string.Join(' ', (await shown)!.Columns(Columns))).IsEqualTo("id city");

        static async Task<IReadOnlyList<FormChoice>> LoadAsync(FormValues values)
        {
            await Task.Yield();
            FormChoice[] common = [new("id", null, string.Empty, true), new("city")];
            return values.Text(Name) == Stores ? [.. common, new("size")] : common;
        }
    });

    /// <summary>A suggestion that arrives in the field with the keyboard is replaced by what the user types.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task TypedTextReplacesTheSuggestion() => Interface.RunAsync(static async view =>
    {
        const string typed = "x";
        var arrived = new TaskCompletionSource<IReadOnlyList<FormChoice>>(TaskCreationOptions.RunContinuationsAsynchronously);
        FormField[] fields =
        [
            FormField.Text(Name, NameLabel) with { Suggest = static values => values.Text(Columns) },
            FormField.EditableChoice(Columns, ColumnsLabel) with { Load = (_, _) => arrived.Task },
        ];
        var shown = FormDialog.ShowAsync(view.Shell, new("Key", Create, fields));
        var field = Interface.Find<TextBox>(view.Shell.Dialogs, static box => Avalonia.Automation.AutomationProperties.GetName(box) == NameLabel);
        await Assert.That(field.Focus()).IsTrue();
        arrived.SetResult([new(Orders) { IsChecked = true }]);
        await Interface.UntilAsync(() => field.Text == Orders);
        await Assert.That(field.IsFocused).IsTrue();
        Interface.Type(view, typed);
        Interface.Click(view.Shell.Dialogs, Create);
        await Assert.That((await shown)!.Text(Name)).IsEqualTo(typed);
    });

    /// <summary>The only value that a source offers is entered already, but it does not replace typed text.</summary>
    /// <param name="typed">Text of the field before the values arrive.</param>
    /// <param name="expected">Text afterwards.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("", "main.log_change")]
    [Arguments("other", "other")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task OnlyChoiceIsEntered(string typed, string expected) => Interface.RunAsync(async view =>
    {
        var arrived = new TaskCompletionSource<IReadOnlyList<FormChoice>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var field = FormField.EditableChoice(Name, "Function") with { Default = typed, Load = (_, _) => arrived.Task };
        var shown = FormDialog.ShowAsync(view.Shell, new("Trigger", Create, [field]));
        arrived.SetResult([new("main.log_change") { IsChecked = true }]);
        var list = Interface.Find<ComboBox>(view.Shell.Dialogs);
        await Interface.UntilAsync(() => list.ItemCount == 1);
        Interface.Click(view.Shell.Dialogs, Create);
        await Assert.That((await shown)!.Text(Name)).IsEqualTo(expected);
    });

    /// <summary>The button waits for values that are still read, also when they depend on each other, instead of asking for a value that nobody could choose yet.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task QuickAnswerWaitsForValues() => Interface.RunAsync(static async view =>
    {
        var arrived = new TaskCompletionSource<IReadOnlyList<FormChoice>>(TaskCreationOptions.RunContinuationsAsynchronously);
        FormField[] fields =
        [
            FormField.Choice(Name, NameLabel) with { IsRequired = true, Load = (_, _) => arrived.Task },
            FormField.Choice(Columns, ColumnsLabel) with { IsRequired = true, DependsOn = [Name], Load = static (values, _) => Task.FromResult(Below(values)) },
        ];
        var shown = FormDialog.ShowAsync(view.Shell, new("Key", Create, fields));
        Interface.Click(view.Shell.Dialogs, Create);
        await Assert.That(FormKeys.Shows(view, Marked)).IsFalse();
        arrived.SetResult([new(Orders)]);
        var values = (await shown)!;
        await Assert.That((values.Text(Name), values.Text(Columns))).IsEqualTo((Orders, Stores));

        static IReadOnlyList<FormChoice> Below(FormValues values) => values.Text(Name).Length == 0 ? [] : [new(Stores)];
    });

    /// <summary>The sentence below a field follows the other values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task SentencesFollowValues() => Interface.RunAsync(static async view =>
    {
        const string hint = "Write a date.";
        FormField[] fields = [FormField.Text(Name, NameLabel, Orders), FormField.Text(Columns, "Value") with { Hint = static values => values.Text(Name) == Stores ? hint : string.Empty }];
        var shown = FormDialog.ShowAsync(view.Shell, new("Condition", Create, fields));
        await Assert.That(FormKeys.Shows(view, hint)).IsFalse();
        FormKeys.Enter(view, NameLabel, Stores);
        await Interface.UntilAsync(() => FormKeys.Shows(view, hint));
        FormKeys.Enter(view, NameLabel, Orders);
        await Interface.UntilAsync(() => !FormKeys.Shows(view, hint));
        Interface.Press(view, PhysicalKey.Escape);
        await Assert.That(await shown).IsNull();
    });
}
