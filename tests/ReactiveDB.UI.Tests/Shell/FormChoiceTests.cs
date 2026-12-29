// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Concurrent;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.Tests.Features.Transfer;
using ReactiveDB.UI.Tests.Views;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Tests.Shell;

/// <summary>Checks that what the user has chosen in a form is never replaced by something else when the offered values are read again.</summary>
public sealed class FormChoiceTests
{
    /// <summary>Field on which the others depend.</summary>
    private const string Table = "table";

    /// <summary>Label of the first field.</summary>
    private const string TableLabel = "Table";

    /// <summary>Field whose values are read.</summary>
    private const string Column = "column";

    /// <summary>Label of the field whose values are read.</summary>
    private const string ColumnLabel = "Column";

    /// <summary>Primary button.</summary>
    private const string Compare = "Compare";

    /// <summary>First table.</summary>
    private const string Orders = "orders";

    /// <summary>Second table.</summary>
    private const string Stores = "stores";

    /// <summary>Column that is chosen.</summary>
    private const string Name = "name";

    /// <summary>Column that only the second table has.</summary>
    private const string Title = "title";

    /// <summary>Columns of a table that has a box to find them.</summary>
    private const int ManyColumns = 30;

    /// <summary>A column that is chosen while the columns of another table are read is used only when that table has it. Otherwise the form asks, and does not take the first column.</summary>
    /// <param name="hasName">Whether the other table has the chosen column.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task LateValuesDoNotReplaceAChoice(bool hasName) => Interface.RunAsync(async view =>
    {
        var arrived = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        FormField[] fields =
        [
            FormField.Choice(Table, TableLabel, FormChoice.From(Orders, Stores)),
            FormField.Choice(Column, ColumnLabel) with { DependsOn = [Table], Load = ReadAsync },
        ];
        var shown = FormDialog.ShowAsync(view.Shell, new("Data", Compare, fields));
        var column = Box(view, ColumnLabel);
        await Interface.UntilAsync(() => column.ItemCount == 1 + 1);
        FormKeys.Choose(view, TableLabel, Stores);
        FormKeys.Choose(view, ColumnLabel, Name);
        await Assert.That(column.SelectedItem?.ToString()).IsEqualTo(Name);
        Interface.Click(view.Shell.Dialogs, Compare);
        await Assert.That(shown.IsCompleted).IsFalse();
        arrived.SetResult();
        if (hasName)
        {
            await Assert.That((await shown)!.Choice<string>(Column)).IsEqualTo($"{Stores}.{Name}");
            return;
        }

        await Interface.UntilAsync(() => FormKeys.Shows(view, FormInput.NoChoice));
        await Assert.That(shown.IsCompleted).IsFalse();
        await Assert.That(column.SelectedItem).IsNull();
        await Assert.That(Interface.Focused(view)).IsSameReferenceAs(column);
        Interface.Press(view, PhysicalKey.ArrowDown);
        await Interface.UntilAsync(() => !FormKeys.Shows(view, FormInput.NoChoice));
        Interface.Click(view.Shell.Dialogs, Compare);
        await Assert.That((await shown)!.Choice<string>(Column)).IsEqualTo($"{Stores}.code");

        async Task<IReadOnlyList<FormChoice>> ReadAsync(FormValues values, CancellationToken cancellationToken)
        {
            if (values.Text(Table) == Orders)
            {
                return Of(Orders, "id", Name);
            }

            await arrived.Task.WaitAsync(cancellationToken);
            return hasName ? Of(Stores, "code", Title, Name) : Of(Stores, "code", Title);
        }

        static FormChoice[] Of(string table, params string[] columns) => Array.ConvertAll(columns, column => new FormChoice(column, $"{table}.{column}"));
    });

    /// <summary>Another table has its own first column. The choice for the earlier table does not ask the user to choose again.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task AnotherTableStartsAgain() => Interface.RunAsync(static async view =>
    {
        FormField[] fields =
        [
            FormField.Choice(Table, TableLabel, FormChoice.From(Orders, Stores)),
            FormField.Choice(Column, ColumnLabel) with
            {
                DependsOn = [Table],
                Load = static (values, _) => Task.FromResult<IReadOnlyList<FormChoice>>(values.Text(Table) == Orders ? FormChoice.From("id", Name) : FormChoice.From("code", Title)),
            },
        ];
        var shown = FormDialog.ShowAsync(view.Shell, new("Data", Compare, fields));
        var column = Box(view, ColumnLabel);
        await Interface.UntilAsync(() => column.ItemCount == 1 + 1);
        FormKeys.Choose(view, ColumnLabel, Name);
        FormKeys.Choose(view, TableLabel, Stores);
        await Interface.UntilAsync(() => column.SelectedItem?.ToString() == "code");
        Interface.Click(view.Shell.Dialogs, Compare);
        await Assert.That((await shown)!.Text(Column)).IsEqualTo("code");
    });

    /// <summary>A column that is chosen right after another table, before the form has noticed the change, stays chosen in the columns of that table.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task QuickChoiceStays() => Interface.RunAsync(static async view =>
    {
        FormField[] fields =
        [
            FormField.Choice(Table, TableLabel, FormChoice.From(Orders, Stores)),
            FormField.Choice(Column, ColumnLabel) with
            {
                DependsOn = [Table],
                Load = static (values, _) => Task.FromResult<IReadOnlyList<FormChoice>>(values.Text(Table) == Orders ? FormChoice.From("id", Name) : FormChoice.From("code", Title, Name)),
            },
        ];
        var shown = FormDialog.ShowAsync(view.Shell, new("Data", Compare, fields));
        var column = Box(view, ColumnLabel);
        await Interface.UntilAsync(() => column.ItemCount == 1 + 1);
        (Box(view, TableLabel).SelectedIndex, column.SelectedIndex) = (1, 1);
        await Interface.UntilAsync(() => column.ItemCount == 1 + 1 + 1);
        await Assert.That(column.SelectedItem?.ToString()).IsEqualTo(Name);
        Interface.Click(view.Shell.Dialogs, Compare);
        await Assert.That((await shown)!.Text(Column)).IsEqualTo(Name);
    });

    /// <summary>A read that fails, and one that succeeds afterwards, keep the chosen column and the marks.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task FailedReadKeepsTheChoices() => Interface.RunAsync(static async view =>
    {
        var reads = new ConcurrentDictionary<string, int>(StringComparer.Ordinal);
        var fails = false;
        FormField[] fields =
        [
            FormField.Choice(Column, ColumnLabel) with { Load = (_, _) => ReadAsync(Column) },
            FormField.Columns(Table, "Values") with { Load = (_, _) => ReadAsync(Table) },
        ];
        using var form = FormView.Create(new("Data", Compare, fields), new(view, view.Shell.Steps), null);
        _ = view.Shell.Pages.Open("page", () => new FakePage("page") { Content = form });
        await form.WhenLoadedAsync(CancellationToken.None);
        var box = Interface.Find<ComboBox>(form);
        Interface.Focus(box);
        Interface.Press(view, PhysicalKey.ArrowDown);
        var list = Interface.Find<ListBox>(form);
        list.SelectedIndex = 1;
        Interface.Focus(list.ContainerFromIndex(1)!);
        Interface.Press(view, PhysicalKey.Space);
        await Assert.That((form.Values.Text(Column), string.Join(' ', form.Values.Columns(Table)))).IsEqualTo((Name, "id name"));
        foreach (var isFailure in (bool[])[true, false])
        {
            fails = isFailure;
            var (choices, marks) = (reads[Column], reads[Table]);
            form.Reload();
            await form.WhenLoadedAsync(CancellationToken.None);
            await Assert.That((reads[Column], reads[Table])).IsEqualTo((choices + 1, marks + 1));
            await Assert.That((form.Values.Text(Column), string.Join(' ', form.Values.Columns(Table)))).IsEqualTo((Name, "id name"));
        }

        await Assert.That(Interface.Focused(view)).IsSameReferenceAs(list.ContainerFromIndex(1));

        Task<IReadOnlyList<FormChoice>> ReadAsync(string field)
        {
            _ = reads.AddOrUpdate(field, 1, static (_, count) => count + 1);
            return fails
                ? Task.FromException<IReadOnlyList<FormChoice>>(new InvalidOperationException("The database is locked."))
                : Task.FromResult<IReadOnlyList<FormChoice>>([new("id", null, string.Empty, field == Table), new(Name), new("city")]);
        }
    });

    /// <summary>A list that the user has opened stays open, with the keyboard at the same entry, when its values are read again.</summary>
    /// <param name="isChanged">Whether the values have changed.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task OpenListStays(bool isChanged) => Interface.RunAsync(async view =>
    {
        TaskCompletionSource<IReadOnlyList<FormChoice>>? arrived = null;
        var first = FormChoice.From("id", Name, "city");
        using var form = FormView.Create(
            new("Data", Compare, [FormField.Choice(Column, ColumnLabel) with { Load = (_, _) => arrived?.Task ?? Task.FromResult<IReadOnlyList<FormChoice>>(first) }]),
            new(view, view.Shell.Steps),
            null);
        _ = view.Shell.Pages.Open("page", () => new FakePage("page") { Content = form });
        await form.WhenLoadedAsync(CancellationToken.None);
        arrived = new(TaskCreationOptions.RunContinuationsAsynchronously);
        form.Reload();
        var box = Interface.Find<ComboBox>(form);
        Interface.Focus(box);
        Interface.Press(view, PhysicalKey.F4);
        Interface.Press(view, PhysicalKey.ArrowDown);
        arrived.SetResult(isChanged ? FormChoice.From("code", "id", Name, "city") : FormChoice.From("id", Name, "city"));
        await form.WhenLoadedAsync(CancellationToken.None);
        await Assert.That(box.IsDropDownOpen).IsTrue();
        Interface.Press(view, PhysicalKey.ArrowDown);
        Interface.Press(view, PhysicalKey.Enter);
        await Assert.That(form.Values.Text(Column)).IsEqualTo("city");
        await Interface.UntilAsync(() => box.ItemCount == first.Length + (isChanged ? 1 : 0));
        await Assert.That(form.Values.Text(Column)).IsEqualTo("city");
    });

    /// <summary>The box that finds a column, the buttons and the list never disappear below the keyboard, whatever the other table has.</summary>
    /// <param name="start">Control that has the keyboard: the box, a button, or a row.</param>
    /// <param name="count">Columns of the other table.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("find", 1 + 1)]
    [Arguments("find", 0)]
    [Arguments("All", 0)]
    [Arguments("row", 0)]
    [Arguments("row", 1 + 1)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ColumnsKeepTheKeyboard(string start, int count) => Interface.RunAsync(async view =>
    {
        var arrived = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        FormField[] fields =
        [
            FormField.Choice(Table, TableLabel, FormChoice.From(Orders, Stores)),
            FormField.Columns(Column, "Columns") with { DependsOn = [Table], Load = ReadAsync },
        ];
        var shown = FormDialog.ShowAsync(view.Shell, new("Data", Compare, fields));
        var picker = Interface.Find<ColumnPicker>(view.Shell.Dialogs);
        var list = Interface.Find<ListBox>(picker);
        await Interface.UntilAsync(() => list.ItemCount == ManyColumns);
        FormKeys.Choose(view, TableLabel, Stores);
        var control = start switch
        {
            "find" => Interface.Find<TextBox>(picker),
            "row" => list.ContainerFromIndex(1)!,
            _ => Interface.Find<Button>(picker, button => Interface.NameOf(button) == start),
        };
        Interface.Focus(control);
        arrived.SetResult();
        await Interface.UntilAsync(() => list.ItemCount == count);
        await Assert.That(FocusFinder.IsWithin(picker)).IsTrue();
        await Assert.That(Interface.Focused(view)!.IsEffectivelyVisible).IsTrue();
        if (start == "find")
        {
            Interface.Type(view, "x");
            await Assert.That(((TextBox)control).Text).IsEqualTo("x");
        }

        Interface.Press(view, PhysicalKey.Escape);
        await Assert.That(await shown).IsNull();

        async Task<IReadOnlyList<FormChoice>> ReadAsync(FormValues values, CancellationToken cancellationToken)
        {
            var isFirst = values.Text(Table) == Orders;
            if (!isFirst)
            {
                await arrived.Task.WaitAsync(cancellationToken);
            }

            var choices = new FormChoice[isFirst ? ManyColumns : count];
            for (var index = 0; index < choices.Length; index++)
            {
                choices[index] = new($"{values.Text(Table)} {index}");
            }

            return choices;
        }
    });

    /// <summary>Finds a drop-down of the dialog.</summary>
    /// <param name="view">Main view.</param>
    /// <param name="label">Label.</param>
    /// <returns>The drop-down.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static ComboBox Box(MainView view, string label) => Interface.Find<ComboBox>(view.Shell.Dialogs, box => AutomationProperties.GetName(box) == label);
}
