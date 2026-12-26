// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.State.Design;
using ReactiveDB.UI.Tests.Data;
using ReactiveDB.UI.Tests.Views;
using ReactiveDB.UI.Views;
using ReactiveDB.UI.Views.Design;

namespace ReactiveDB.UI.Tests.Features.Design;

/// <summary>Uses the structure of a table while it is read again and its parts get other places.</summary>
public sealed class StructureReloadTests
{
    /// <summary>The table.</summary>
    private const string Customers = "customers";

    /// <summary>Index that the user works with.</summary>
    private const string CityIndex = "customers_city_idx";

    /// <summary>Indexes after another person has added one, which the source lists first.</summary>
    private const string Indexes = "customers_by_name_idx, customers_city_idx";

    /// <summary>Index that the other person has added.</summary>
    private const string NameIndex = "customers_by_name_idx";

    /// <summary>Button that removes the index that the user works with.</summary>
    private const string RemoveIndex = "Remove customers_city_idx";

    /// <summary>Position of the city column.</summary>
    private const int City = 2;

    /// <summary>Tables of the tests.</summary>
    private const string Script = """
        CREATE TABLE customers(id INTEGER PRIMARY KEY, name VARCHAR NOT NULL, city VARCHAR);
        CREATE INDEX customers_city_idx ON customers(city);
        """;

    /// <summary>What another person does. The source lists the new index before the known one.</summary>
    private const string Change = "CREATE INDEX customers_by_name_idx ON customers(name)";

    /// <summary>Verifies that settings are applied to the index whose form was opened, also when it is at another place afterwards, and that the keyboard goes to it.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task SettingsStayWithTheirPart() => Interface.RunAsync(static async view =>
    {
        var (designer, reading) = await ReloadAsync(view, Change);
        designer.Open(new(DesignPart.Indexes, 0));
        var dialog = await DesignWindow.DialogAsync(view);
        await Assert.That(DesignWindow.Texts(dialog)).Contains($"Index {CityIndex}");
        reading.Open();
        await Interface.UntilAsync(() => designer.Design.Current.Indexes.Count == City);
        MakeUnique(dialog);
        await DesignWindow.AcceptAsync(view, "Apply");
        await Assert.That(Names(designer)).IsEqualTo(Indexes);
        await Assert.That((designer.Design.Current.Indexes[0].IsUnique, designer.Design.Current.Indexes[1].IsUnique)).IsEqualTo((false, true));
        await Assert.That(DesignWindow.Focused(view)).StartsWith(CityIndex);
    });

    /// <summary>Verifies that settings of a part that somebody else has deleted meanwhile change no other part, and that this is told.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task SettingsOfAMissingPartAreDropped() => Interface.RunAsync(static async view =>
    {
        var (designer, reading) = await ReloadAsync(view, $"DROP INDEX {CityIndex}; {Change}");
        designer.Open(new(DesignPart.Indexes, 0));
        var dialog = await DesignWindow.DialogAsync(view);
        reading.Open();
        await Interface.UntilAsync(() => Names(designer) == NameIndex);
        MakeUnique(dialog);
        Interface.Click(dialog, "Apply");
        await Interface.ReportsAsync(view.Shell.Work, "customers does not have this part any more");
        await Assert.That((Names(designer), designer.Design.IsChanged)).IsEqualTo((NameIndex, false));
    });

    /// <summary>Verifies that the keyboard stays at the button and at the name of the same part, with the selected text.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task KeyboardStaysWithItsPart() => Interface.RunAsync(static async view =>
    {
        var (designer, reading) = await ReloadAsync(view, Change);
        designer.Focus(new(DesignPart.Indexes, 0));
        Interface.Press(view, PhysicalKey.Tab, RawInputModifiers.Shift);
        await Assert.That(DesignWindow.Focused(view)).IsEqualTo(RemoveIndex);
        reading.Open();
        await Interface.UntilAsync(() => Names(designer) == Indexes);
        await Assert.That(DesignWindow.Focused(view)).IsEqualTo(RemoveIndex);
        Interface.Press(view, PhysicalKey.Enter);
        await Assert.That(Names(designer)).IsEqualTo(NameIndex);
        designer.Design.Discard();

        reading = await ReloadAsync(view, designer, $"DROP INDEX {NameIndex}; ALTER TABLE customers DROP COLUMN name");
        designer.Focus(new(DesignPart.Columns, City));
        var name = (TextBox)Interface.Focused(view)!;
        (name.SelectionStart, name.SelectionEnd) = (1, City);
        reading.Open();
        await Interface.UntilAsync(() => designer.Design.Current.Columns.Count == City);
        name = (TextBox)Interface.Focused(view)!;
        await Assert.That((name.Text, name.SelectedText)).IsEqualTo(("city", "i"));
    });

    /// <summary>Verifies that the keyboard stays with a line that is created again, because another person has added parts before and after it.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task KeyboardStaysInNewLines() => Interface.RunAsync(static async view =>
    {
        var (designer, reading) = await ReloadAsync(view, "ALTER TABLE customers ADD COLUMN phone VARCHAR; CREATE INDEX customers_phone_idx ON customers(phone)");
        designer.Focus(new(DesignPart.Indexes, 0));
        Interface.Press(view, PhysicalKey.Tab, RawInputModifiers.Shift);
        await Assert.That(DesignWindow.Focused(view)).IsEqualTo(RemoveIndex);
        reading.Open();
        await Interface.UntilAsync(() => designer.Design.Current.Indexes.Count == City);
        await Assert.That(Names(designer)).StartsWith(CityIndex);
        await Assert.That(DesignWindow.Focused(view)).IsEqualTo(RemoveIndex);
    });

    /// <summary>Verifies that the keyboard has a place after the line that had it was undone.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task UndoneLinesGiveTheKeyboardOn() => Interface.RunAsync(static async view =>
    {
        const string added = "Name of column 4";
        const string neighbor = "More settings of column 3";
        var session = await DesignWindow.OpenAsync(view, Script);
        var designer = await DesignWindow.OpenStructureAsync(view, session, Customers);
        designer.Add(DesignPart.Columns);
        await Assert.That(DesignWindow.Focused(view)).IsEqualTo(added);
        Interface.Press(view, PhysicalKey.Z, RawInputModifiers.Control);
        await Assert.That((designer.Design.IsChanged, DesignWindow.Focused(view))).IsEqualTo((false, neighbor));
        Interface.Press(view, PhysicalKey.Y, RawInputModifiers.Control);
        await Assert.That((designer.Design.IsChanged, DesignWindow.Focused(view))).IsEqualTo((true, neighbor));
    });

    /// <summary>Verifies that a button that is held while the table is read again removes the part that it showed.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task HeldButtonsKeepTheirPart() => Interface.RunAsync(static async view =>
    {
        var (designer, reading) = await ReloadAsync(view, Change);
        designer.Focus(new(DesignPart.Indexes, 0));
        Interface.Draw();
        var button = Interface.Find<Button>(designer, static button => Interface.NameOf(button) == RemoveIndex);
        var window = TopLevel.GetTopLevel(view)!;
        var point = button.TranslatePoint(new Rect(button.Bounds.Size).Center, window)!.Value;
        window.MouseDown(point, MouseButton.Left);
        reading.Open();

        // Nothing tells that the table has arrived, so other reads follow, which end after it.
        for (var read = 0; read <= City; read++)
        {
            _ = await Task.Run(() => DesignWindow.DescribeAsync(view.Shell.Sources.Items[0], Customers).AsTask());
        }

        window.MouseUp(point, MouseButton.Left);
        await Interface.UntilAsync(() => designer.Design.IsChanged);
        await Assert.That(Names(designer)).DoesNotContain(CityIndex);
    });

    /// <summary>Verifies that the menu of a column acts on this column, also when the table is read again while the menu is open.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task MenusStayWithTheirColumn() => Interface.RunAsync(static async view =>
    {
        var (designer, reading) = await ReloadAsync(view, "ALTER TABLE customers DROP COLUMN name; ALTER TABLE customers ADD COLUMN phone VARCHAR");
        var (known, missing) = (designer.ColumnMenu(new(DesignPart.Columns, City)), designer.ColumnMenu(new(DesignPart.Columns, 1)));
        reading.Open();
        await Interface.UntilAsync(() => DesignWindow.Columns(designer.Design.Current) == "id, city, phone");
        Remove(known);
        await Assert.That(DesignWindow.Columns(designer.Design.Current)).IsEqualTo("id, phone");
        Remove(missing);
        await Assert.That(DesignWindow.Columns(designer.Design.Current)).IsEqualTo("id, phone");
        await Assert.That(DesignWindow.Texts(designer)).Contains("name is not a column of this table any more.");
    });

    /// <summary>
    /// Verifies that the keyboard has a place after a review that leaves nothing to review and after the last step was undone, and that the buttons that jump to a part keep it.
    /// The place is a button that changes nothing when a key is pressed once more, and the list does not move.
    /// </summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ButtonsGiveTheKeyboardOn() => Interface.RunAsync(static async view =>
    {
        const double width = 1600;
        const double height = 800;
        Interface.Resize(view, width, height);
        var session = await DesignWindow.OpenAsync(view, Script);
        var designer = await DesignWindow.OpenStructureAsync(view, session, Customers);
        designer.Design.Edit(null, static table => DesignEdits.Rename(table, City, "town", SqlDialects.Native));
        await Assert.That(Button(designer, "Review changes…").Focus()).IsTrue();
        Interface.Press(view, PhysicalKey.Enter);
        _ = await DesignWindow.DialogAsync(view);
        await DesignWindow.AcceptAsync(view, "Run these changes");
        await Assert.That(designer.Design.IsChanged).IsFalse();
        await Assert.That(Interface.Focused(view) is DropDownButton { Content: "Add" }).IsTrue();

        designer.Design.Edit(null, static table => DesignEdits.Rename(table, City, "place", SqlDialects.Native));
        await Assert.That(Button(designer, "Undo (Ctrl+Z)").Focus()).IsTrue();
        Interface.Press(view, PhysicalKey.Enter);
        await Assert.That(designer.Design.IsChanged).IsFalse();
        await Assert.That(Interface.Focused(view) is DropDownButton { Content: "Add" }).IsTrue();

        await Assert.That(Button(designer, "Indexes 1").Focus()).IsTrue();
        designer.Design.Edit(null, static table => table with { Indexes = [] });
        await Assert.That(Interface.Focused(view)).IsSameReferenceAs(Button(designer, "Indexes 0"));
    });

    /// <summary>Opens the structure of the table and reads it again after another person has changed the table.</summary>
    /// <param name="view">Window content.</param>
    /// <param name="change">What the other person does.</param>
    /// <returns>The designer, and what stops the read.</returns>
    private static async Task<(TableDesigner Designer, RequestGate Reading)> ReloadAsync(MainView view, string change)
    {
        var session = await DesignWindow.OpenHeldAsync(view, Script);
        var designer = await DesignWindow.OpenStructureAsync(view, session, Customers);
        return (designer, await ReloadAsync(view, designer, change));
    }

    /// <summary>Reads the structure again after another person has changed the table.</summary>
    /// <param name="view">Window content.</param>
    /// <param name="designer">Designer.</param>
    /// <param name="change">What the other person does.</param>
    /// <returns>What stops the read.</returns>
    private static async Task<RequestGate> ReloadAsync(MainView view, TableDesigner designer, string change)
    {
        await Assert.That(designer.Design.IsChanged).IsFalse();
        var session = (HeldSession)view.Shell.Sources.Items[0];
        _ = await session.ExecuteAsync(change, CancellationToken.None);
        var reading = session.Hold(nameof(ISchemaCatalog.DescribeAsync));
        Interface.Press(view, PhysicalKey.F5);
        await Interface.UntilAsync(() => reading.IsReached);
        return reading;
    }

    /// <summary>Joins the names of the indexes in their order.</summary>
    /// <param name="designer">Designer.</param>
    /// <returns>The names.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Names(TableDesigner designer) => SqlList.Join(designer.Design.Current.Indexes, static index => index.Name);

    /// <summary>Selects the setting of an index that every value occurs once.</summary>
    /// <param name="dialog">Form of the index.</param>
    private static void MakeUnique(DialogLayer dialog) =>
        Interface.Find<CheckBox>(dialog, static box => Interface.NameOf(box) == "Each combination of values can occur only once").IsChecked = true;

    /// <summary>Finds a button.</summary>
    /// <param name="designer">Designer.</param>
    /// <param name="name">Text.</param>
    /// <returns>The button.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static Button Button(TableDesigner designer, string name) => Interface.Find<Button>(designer, button => Interface.NameOf(button) == name);

    /// <summary>Chooses the entry of a menu that removes the column.</summary>
    /// <param name="menu">Entries.</param>
    private static void Remove(IReadOnlyList<Control> menu)
    {
        foreach (var entry in menu)
        {
            if (entry is MenuItem { Header: "Remove column" })
            {
                entry.RaiseEvent(new(MenuItem.ClickEvent));
            }
        }
    }
}
