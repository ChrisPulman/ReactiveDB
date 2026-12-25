// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.Input;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Results;
using ReactiveDB.UI.Features;
using ReactiveDB.UI.Features.Queries;
using ReactiveDB.UI.Tests.Data;
using ReactiveDB.UI.Tests.Data.Model;
using ReactiveDB.UI.Tests.Features.Design;
using ReactiveDB.UI.Tests.Views;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Tests.Features.Model;

/// <summary>Uses the dialogs for sample data and dependents, and copies C#, like a user.</summary>
public sealed class SampleFormTests
{
    /// <summary>Tables of the test.</summary>
    private const string Tables = """
        CREATE TABLE customers (id INTEGER PRIMARY KEY, name VARCHAR(30) NOT NULL, city VARCHAR(40));
        CREATE TABLE orders (id INTEGER PRIMARY KEY, customer_id INTEGER NOT NULL REFERENCES customers(id), total DECIMAL(8,2));
        CREATE VIEW big_orders AS SELECT * FROM orders WHERE total > 100;
        """;

    /// <summary>Name of the first table.</summary>
    private const string Customers = "customers";

    /// <summary>Table with a reference.</summary>
    private const string Orders = "orders";

    /// <summary>Entry of the view of that table.</summary>
    private const string BigOrders = "big_orders, view";

    /// <summary>Name of the list of dependents.</summary>
    private const string Uses = "Entries that use it";

    /// <summary>Name of the input for the number of rows.</summary>
    private const string NumberOfRows = "Number of rows";

    /// <summary>Rows in the preview.</summary>
    private const int PreviewRows = 20;

    /// <summary>Smallest window width.</summary>
    private const double SmallestWidth = 640;

    /// <summary>Smallest window height.</summary>
    private const double SmallestHeight = 420;

    /// <summary>Primary button of the dialog for sample data.</summary>
    private const string AddRows = "Add rows";

    /// <summary>Longest wait for a dialog to finish.</summary>
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

    /// <summary>The preview follows the settings, mistakes are explained, and the rows are stored.</summary>
    /// <param name="width">Window width.</param>
    /// <param name="height">Window height.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(640, 420)]
    [Arguments(1280, 860)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task FillsATable(double width, double height) => ModelSources.ShowAsync(ModelSources.Native, Tables, async (view, _) =>
    {
        const int entered = 25;
        Interface.Resize(view, width, height);
        var shown = FormProbe.Open(view, ModelFeature.Fill, Item(Customers));
        await WaitAsync(view, NumberOfRows);
        await FormProbe.CheckAsync(view);
        await Assert.That(FormProbe.NameOf(Interface.Focused(view))).IsEqualTo(NumberOfRows);
        Interface.Type(view, entered.ToString(System.Globalization.CultureInfo.InvariantCulture));
        var preview = Interface.Find<GridPanel>(view.Shell.Dialogs);
        await Assert.That(Rows(preview).Count).IsEqualTo(PreviewRows);
        var city = FormProbe.Find<ComboBox>(view, "Values of city");
        city.SelectedItem = "From a list";
        FormProbe.Find<TextBox>(view, "Setting of city").Text = string.Empty;
        await Assert.That(Interface.Find<Button>(view.Shell.Dialogs, static button => Interface.NameOf(button) == AddRows).IsEffectivelyEnabled).IsFalse();
        FormProbe.Find<TextBox>(view, "Setting of city").Text = "Rome, Oslo";
        FormProbe.Find<TextBox>(view, "Empty rows of city in percent").Text = "0";
        await Assert.That(Rows(preview).Row(0)![^1] as string).IsIn("Rome", "Oslo");
        Interface.Press(view, PhysicalKey.Enter);
        await shown.WaitAsync(Patience);
        var session = view.Shell.Sources.Items[0];
        await Assert.That(await SessionReader.TextAsync(session, "SELECT count(*), count(DISTINCT city) FROM customers WHERE city IN ('Rome', 'Oslo')")).IsEqualTo("25|2");
        await Assert.That(view.Shell.Pages.Current?.Item?.Name).IsEqualTo(Customers);
    });

    /// <summary>The rows are read again only on the page of the table. An editor in which the user has gone on meanwhile must not run its text.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task LateRowsRunNoEditor() => Interface.RunAsync(static async view =>
    {
        var session = await DesignWindow.OpenHeldAsync(view, Tables);
        view.Shell.OpenEditor!(session, "INSERT INTO customers VALUES (5000, 'Ann', 'Oslo')", null);
        var editor = (QueryPage)view.Shell.Pages.Current!;
        var shown = FormProbe.Open(view, ModelFeature.Fill, Item(Customers));
        await WaitAsync(view, NumberOfRows);
        var refresh = session.Hold(nameof(IDataSession.BrowseAsync));
        Interface.Press(view, PhysicalKey.Enter);
        await Interface.UntilAsync(() => refresh.IsReached);
        Interface.Press(view, PhysicalKey.End);
        refresh.Open();
        await shown.WaitAsync(Patience);
        await Assert.That(view.Shell.Pages.Current).IsSameReferenceAs(editor);
        await Assert.That((editor.Query.CanCancel, editor.Query.Current is null)).IsEqualTo((false, true));
        await Assert.That(await SessionReader.TextAsync(session, "SELECT count(*) FROM customers")).IsEqualTo("1000");
    });

    /// <summary>The form opens while the user continues elsewhere. Keys that are not meant for it add no rows.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task LateFormAddsNothing() => ModelSources.ShowAsync(ModelSources.Native, Tables, static async (view, _) =>
    {
        using var typing = Interface.ContinueDuring(view.Shell, $"Reading {Customers}");
        var shown = FormProbe.Open(view, ModelFeature.Fill, Item(Customers));
        await WaitAsync(view, NumberOfRows);
        Interface.Type(view, "5");
        Interface.Press(view, PhysicalKey.Enter);
        await Assert.That(view.Shell.Dialogs.IsOpen).IsTrue();
        await Assert.That(FormProbe.Find<TextBox>(view, NumberOfRows).Text).IsEqualTo("1000");
        Interface.Press(view, PhysicalKey.Escape);
        Interface.Press(view, PhysicalKey.Escape);
        await shown.WaitAsync(Patience);
        await Assert.That(await SessionReader.TextAsync(view.Shell.Sources.Items[0], "SELECT count(*) FROM customers")).IsEqualTo("0");
    });

    /// <summary>A table with a thousand columns opens without a delay, and the keyboard reaches columns that are not visible.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task WideTablesStayFluid()
    {
        const int columns = 1000;
        const int mostInputs = 60;
        const int inputsPerLine = 2;
        const int steps = 20;
        var script = new System.Text.StringBuilder("CREATE TABLE wide (id INTEGER PRIMARY KEY");
        for (var column = 1; column < columns; column++)
        {
            _ = script.Append(", c").Append(column).Append(" INTEGER NOT NULL");
        }

        await ModelSources.ShowAsync(ModelSources.Native, script.Append(");").ToString(), static async (view, _) =>
        {
            var started = System.Diagnostics.Stopwatch.GetTimestamp();
            var shown = FormProbe.Open(view, ModelFeature.Fill, Item("wide"));
            await WaitAsync(view, NumberOfRows);
            GridWindow.Draw();
            await TestContext.Current!.OutputWriter.WriteLineAsync($"1,000 columns: {System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds:N0} ms");
            await Assert.That(Interface.Find<GridPanel>(view.Shell.Dialogs).IsEffectivelyVisible).IsTrue();
            var inputs = 0;
            foreach (var visual in Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(view.Shell.Dialogs))
            {
                inputs += visual is ComboBox ? 1 : 0;
            }

            await Assert.That(inputs).IsLessThan(mostInputs);
            Interface.Resize(view, SmallestWidth, SmallestHeight);
            await Assert.That(FormProbe.Find<ComboBox>(view, "Values of id").Focus(NavigationMethod.Tab)).IsTrue();
            for (var step = 0; step < steps * inputsPerLine; step++)
            {
                Interface.Press(view, PhysicalKey.Tab);
                GridWindow.Draw();
            }

            await Assert.That(FormProbe.NameOf(Interface.Focused(view))).IsEqualTo($"Values of c{steps}");
            Interface.Press(view, PhysicalKey.Escape);
            await shown.WaitAsync(Patience);
        });
    }

    /// <summary>Going back shows what was found before, even when the entry is gone by now.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task EarlierDependentsStay() => ModelSources.ShowAsync(ModelSources.Native, Tables, static async (view, _) =>
    {
        var shown = FormProbe.Open(view, ModelFeature.Uses, Item(Orders));
        await WaitAsync(view, Uses);
        await Assert.That(Selected(view)).StartsWith(BigOrders);
        Interface.Press(view, PhysicalKey.ArrowRight, RawInputModifiers.Alt);
        await Interface.UntilAsync(() => Selected(view).Length == 0);
        await Assert.That(await SessionReader.TextAsync(view.Shell.Sources.Items[0], "DROP VIEW big_orders; DROP TABLE orders;")).IsEqualTo("affected 0");
        Interface.Press(view, PhysicalKey.ArrowLeft, RawInputModifiers.Alt);
        await Interface.UntilAsync(() => Selected(view).StartsWith(BigOrders, StringComparison.Ordinal));
        Interface.Press(view, PhysicalKey.Escape);
        await shown.WaitAsync(Patience);
    });

    /// <summary>The list of dependents follows them further with keys and opens the chosen one.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task FollowsDependents() => ModelSources.ShowAsync(ModelSources.Native, Tables, static async (view, _) =>
    {
        Interface.Resize(view, SmallestWidth, SmallestHeight);
        var shown = FormProbe.Open(view, ModelFeature.Uses, Item(Customers));
        await WaitAsync(view, Uses);
        await FormProbe.CheckAsync(view);
        await Assert.That(Selected(view)).StartsWith("orders, table, refers to it");
        Interface.Press(view, PhysicalKey.ArrowRight, RawInputModifiers.Alt);
        await Interface.UntilAsync(() => Selected(view).StartsWith(BigOrders, StringComparison.Ordinal));
        Interface.Press(view, PhysicalKey.ArrowLeft, RawInputModifiers.Alt);
        await Interface.UntilAsync(() => Selected(view).StartsWith(Orders, StringComparison.Ordinal));
        Interface.Press(view, PhysicalKey.Enter);
        await shown.WaitAsync(Patience);
        await Assert.That(view.Shell.Pages.Current?.Item?.Name).IsEqualTo(Orders);
    });

    /// <summary>C# for a table is copied to the clipboard.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task CopiesCSharp() => ModelSources.ShowAsync(ModelSources.Native, Tables, static async (view, _) =>
    {
        await FormProbe.Open(view, ModelFeature.CopyCSharp, Item(Customers));
        var text = await Avalonia.Input.Platform.ClipboardExtensions.TryGetTextAsync(TopLevel.GetTopLevel(view)!.Clipboard!);
        await Assert.That(text).Contains("record Customer(int Id, string Name, string? City)");
    });

    /// <summary>Names a table.</summary>
    /// <param name="name">Table name.</param>
    /// <returns>The entry.</returns>
    private static CatalogItem Item(string name) => new(CatalogKind.Table, name, "main");

    /// <summary>Returns the rows of a grid.</summary>
    /// <param name="panel">Grid.</param>
    /// <returns>The rows.</returns>
    private static IRowSource Rows(GridPanel panel) => panel.Grid.Source!;

    /// <summary>Describes the selected dependent entry.</summary>
    /// <param name="view">Main view.</param>
    /// <returns>Text of the entry, or an empty string.</returns>
    private static string Selected(MainView view) => FormProbe.Find<ListBox>(view, Uses).SelectedItem?.ToString() ?? string.Empty;

    /// <summary>Waits for a control of the dialog.</summary>
    /// <param name="view">Main view.</param>
    /// <param name="name">Accessible name.</param>
    /// <returns>Completion when it is visible.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static Task WaitAsync(MainView view, string name) => Interface.UntilAsync(() =>
    {
        foreach (var visual in Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(view.Shell.Dialogs))
        {
            if (visual is Control { IsEffectivelyVisible: true } control && FormProbe.NameOf(control) == name)
            {
                return true;
            }
        }

        return false;
    });
}
