// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.Tests.Shell;
using ReactiveDB.UI.Tests.Views;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Tests.Features.Guides;

/// <summary>Checks that a value is chosen in the list of the present table while that list replaces the one of the earlier table.</summary>
public sealed class ChooseTests
{
    /// <summary>Field on which the other depends.</summary>
    private const string Table = "table";

    /// <summary>Label of this field.</summary>
    private const string TableLabel = "Table";

    /// <summary>Field whose values are read.</summary>
    private const string Column = "column";

    /// <summary>Label of this field.</summary>
    private const string ColumnLabel = "Numbers in";

    /// <summary>First table.</summary>
    private const string Customers = "customers";

    /// <summary>Second table.</summary>
    private const string Orders = "orders";

    /// <summary>Column that both tables have at another position.</summary>
    private const string Key = "id";

    /// <summary>Columns of the first table.</summary>
    private static readonly string[] CustomerColumns = ["balance", Key];

    /// <summary>Columns of the second table.</summary>
    private static readonly string[] OrderColumns = [Key, "customer_id", "amount"];

    /// <summary>The list changes after the value was found and before the first key is pressed. The earlier position belongs to another column then.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task FindsTheValueInAChangedList() => Interface.RunAsync(static async view =>
    {
        using var form = Show(view, Task.CompletedTask);
        await form.WhenLoadedAsync(CancellationToken.None);
        await Assert.That(form.Values.Text(Column)).IsEqualTo(CustomerColumns[0]);
        var box = Interface.Find<ComboBox>(form, static box => Avalonia.Automation.AutomationProperties.GetName(box) == ColumnLabel);
        box.GotFocus += (_, _) => form.Offer(Column, FormChoice.From(OrderColumns));
        await GuidePages.ChooseAsync(view, ColumnLabel, Key);
        await Assert.That(box.ItemCount).IsEqualTo(OrderColumns.Length);
        await Assert.That(form.Values.Text(Column)).IsEqualTo(Key);
    });

    /// <summary>The columns of the earlier table are visible until the ones of the present table were read. Their value is not taken for the wanted one.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task WaitsForTheListOfTheTable() => Interface.RunAsync(static async view =>
    {
        var arrived = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var form = Show(view, arrived.Task);
        await form.WhenLoadedAsync(CancellationToken.None);
        await GuidePages.ChooseAsync(view, ColumnLabel, Key);
        var box = Interface.Find<ComboBox>(form, static box => Avalonia.Automation.AutomationProperties.GetName(box) == TableLabel);
        box.SelectedIndex = 1;
        var chosen = GuidePages.ChooseAsync(view, ColumnLabel, Key);
        await Assert.That(chosen.IsCompleted).IsFalse();
        arrived.SetResult();
        await chosen;
        await Assert.That((form.Values.Text(Table), form.Values.Text(Column))).IsEqualTo((Orders, Key));
        await Assert.That(Interface.Focused(view)).IsTypeOf<ComboBox>();
        await Assert.That(((ComboBox)Interface.Focused(view)!).ItemCount).IsEqualTo(OrderColumns.Length);
    });

    /// <summary>Shows a form with a table and its columns.</summary>
    /// <param name="view">Main view.</param>
    /// <param name="arrived">Completes when the columns of the second table can be read.</param>
    /// <returns>The form.</returns>
    private static FormView Show(MainView view, Task arrived)
    {
        FormField[] fields =
        [
            FormField.Choice(Table, TableLabel, FormChoice.From(Customers, Orders)),
            FormField.Choice(Column, ColumnLabel) with { DependsOn = [Table], Load = ReadAsync },
        ];
        var form = FormView.Create(new("Data", "Show", fields), new(view, view.Shell.Steps), null);
        _ = view.Shell.Pages.Open("page", () => new FakePage("page") { Content = form });
        return form;

        async Task<IReadOnlyList<FormChoice>> ReadAsync(FormValues values, CancellationToken cancellationToken)
        {
            if (values.Text(Table) == Customers)
            {
                return FormChoice.From(CustomerColumns);
            }

            await arrived.WaitAsync(cancellationToken);
            return FormChoice.From(OrderColumns);
        }
    }
}
