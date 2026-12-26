// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Tests.Views;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Tests.Features.Tables;

/// <summary>Checks that saved changes can be taken back from the page of a table.</summary>
public sealed class UndoTests
{
    /// <summary>Table with a few rows.</summary>
    private const string Items = """
        CREATE TABLE items (id INTEGER PRIMARY KEY, name VARCHAR);
        INSERT INTO items VALUES (1, 'Apple'), (2, 'Hammer'), (3, 'Pear');
        """;

    /// <summary>Name of the table.</summary>
    private const string Table = "items";

    /// <summary>Command that takes back the latest change.</summary>
    private const string UndoChange = "undo-change";

    /// <summary>Command that lists the changes.</summary>
    private const string History = "undo-history";

    /// <summary>Button that applies a change again.</summary>
    private const string Repeat = "Repeat";

    /// <summary>Lists the names.</summary>
    private const string Names = "SELECT name FROM items ORDER BY id";

    /// <summary>The latest change is taken back, and can be repeated from the history.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task UndoesAndRepeats() => TablePage.RunAsync(Items, Table, static async page =>
    {
        await RenameAsync(page, 0, "Fig");
        await RenameAsync(page, 1, "Saw");
        await page.Shell.Commands.RunAsync(UndoChange);
        await page.SettleAsync();
        await Assert.That(page.Texts("name")).IsEqualTo("Fig Hammer Pear");
        await Assert.That(page.Message).Contains("1 row restored");
        var showing = page.Shell.Commands.RunAsync(History);
        var dialog = await page.DialogAsync();
        await Assert.That(string.Join('\n', LayoutCheck.Problems(dialog))).IsEmpty();
        Interface.Click(Interface.Find<Button>(dialog, static button => Equals(button.Content, Repeat)));
        await showing;
        await page.SettleAsync();
        await Assert.That(page.Texts("name")).IsEqualTo("Fig Saw Pear");
    });

    /// <summary>A row that was changed again is shown with all versions, and only the chosen rows return.</summary>
    /// <param name="overwrites">Whether the later change is replaced.</param>
    /// <param name="expected">Names after the undo.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(true, "Apple Hammer Pear")]
    [Arguments(false, "later Hammer Pear")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task AsksAboutLaterChanges(bool overwrites, string expected) => TablePage.RunAsync(Items, "items", async page =>
    {
        page.Select(0, "name");
        page.Type("Fig");
        page.Press(PhysicalKey.Enter);
        page.Type("Saw");
        page.Press(PhysicalKey.Enter);
        await page.SaveAsync();
        _ = await page.Section.Session.ExecuteAsync("UPDATE items SET name = 'later' WHERE id = 1", CancellationToken.None);
        var undoing = page.Shell.Commands.RunAsync(UndoChange);
        var dialog = await page.DialogAsync();
        await Assert.That(string.Join('\n', LayoutCheck.Problems(dialog))).IsEmpty();
        var choice = overwrites ? "Restore the earlier values of these rows too" : "Leave these rows as they are and undo the rest";
        Interface.Click(Interface.Find<RadioButton>(dialog, button => Avalonia.Automation.AutomationProperties.GetName(button) == choice));
        Interface.Click(Interface.Find<Button>(dialog, static button => button.IsDefault));
        await undoing;
        await page.SettleAsync();
        await Assert.That(page.Texts("name")).IsEqualTo(expected);
    });

    /// <summary>The question about a later change opens while the user continues elsewhere. Keys that are not meant for it undo nothing.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task LateQuestionUndoesNothing() => TablePage.RunAsync(Items, Table, static async page =>
    {
        page.Select(0, "name");
        page.Type("Fig");
        page.Press(PhysicalKey.Enter);
        page.Type("Saw");
        page.Press(PhysicalKey.Enter);
        await page.SaveAsync();
        _ = await page.Section.Session.ExecuteAsync("UPDATE items SET name = 'later' WHERE id = 1", CancellationToken.None);
        using var typing = Interface.ContinueDuring(page.Shell, "Undo: ");
        var undoing = page.Shell.Commands.RunAsync(UndoChange);
        _ = await page.DialogAsync();
        page.Press(PhysicalKey.Enter);
        page.Press(PhysicalKey.Space);
        await Assert.That(page.Shell.Dialogs.IsOpen).IsTrue();
        page.Repeat(PhysicalKey.Escape, 1 + 1);
        await undoing;
        await Assert.That(await page.ReadAsync(Names)).IsEqualTo("later Saw Pear");
    });

    /// <summary>Without a saved change the command says so.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ExplainsNothingToUndo() => TablePage.RunAsync(Items, Table, static async page =>
    {
        // A script changes rows without an entry in the history.
        _ = await page.Section.Session.ExecuteAsync("UPDATE items SET name = 'other' WHERE id = 1", CancellationToken.None);
        await Assert.That(page.Shell.Commands.Find(UndoChange)!.Applies(page.Shell.Target)).IsFalse();
        await page.Shell.Commands.RunAsync(UndoChange);
        await Assert.That(page.Message).IsEqualTo("There is no saved change to undo.");
        var showing = page.Shell.Commands.RunAsync(History);
        var dialog = await page.DialogAsync();
        _ = Interface.Find<TextBlock>(dialog, static text => text.Text == "Nothing was changed yet.");
        page.Press(PhysicalKey.Escape);
        await showing;
        await RenameAsync(page, 1, "Vase");
        await Assert.That(page.Shell.Commands.Find(UndoChange)!.Applies(page.Shell.Target)).IsTrue();
    });

    /// <summary>The button of a change keeps the keyboard when another change is saved while the history is open, so that Enter undoes the chosen one.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ChosenChangeKeepsTheKeyboard() => TablePage.RunAsync(Items, Table, static async page =>
    {
        await RenameAsync(page, 0, "Fig");
        await RenameAsync(page, 1, "Saw");
        var showing = page.Shell.Commands.RunAsync(History);
        var dialog = await page.DialogAsync();
        page.Press(PhysicalKey.Tab);
        var button = (Button)Interface.Focused(page.View)!;
        await Assert.That(Buttons(dialog).IndexOf(button)).IsEqualTo(1);
        var session = (NativeSession)page.Section.Session;
        await session.Undo.TrackAsync(
            "Import rows",
            [page.Rows.Table],
            async token => _ = await session.ExecuteAsync("UPDATE items SET name = 'Plum' WHERE id = 3", token),
            CancellationToken.None);
        await Interface.UntilAsync(() => Buttons(dialog).Count == 1 + 1 + 1);
        await Assert.That(button.IsFocused).IsTrue();
        await Assert.That(Buttons(dialog).IndexOf(button)).IsEqualTo(1 + 1);
        page.Press(PhysicalKey.Enter);
        await showing;
        await Assert.That(await page.ReadAsync(Names)).IsEqualTo("Apple Saw Plum");
    });

    /// <summary>No line moves while the pointer is over the history, so that a click undoes the change that the user sees. The new change appears when the pointer leaves.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task LinesStayUnderThePointer() => TablePage.RunAsync(Items, Table, static async page =>
    {
        await RenameAsync(page, 0, "Fig");
        await RenameAsync(page, 1, "Saw");
        var showing = page.Shell.Commands.RunAsync(History);
        var dialog = await page.DialogAsync();
        Interface.Draw();
        var button = Buttons(dialog)[1];
        var window = TopLevel.GetTopLevel(button)!;
        var point = button.TranslatePoint(new Rect(button.Bounds.Size).Center, window)!.Value;
        window.MouseMove(point);
        var session = (NativeSession)page.Section.Session;
        await session.Undo.TrackAsync(
            "Import rows",
            [page.Rows.Table],
            async token => _ = await session.ExecuteAsync("UPDATE items SET name = 'Plum' WHERE id = 3", token),
            CancellationToken.None);
        await Interface.UntilAsync(() => session.Undo.Entries.Value.Count == 1 + 1 + 1);
        Interface.Draw();
        await Assert.That(Buttons(dialog).IndexOf(button)).IsEqualTo(1);
        window.MouseMove(default);
        await Interface.UntilAsync(() => Buttons(dialog).IndexOf(button) == 1 + 1);
        Interface.Click(button);
        await showing;
        await Assert.That(await page.ReadAsync(Names)).IsEqualTo("Apple Saw Plum");
    });

    /// <summary>When the chosen change is gone, the keyboard goes to the button that closes the history and not to another change.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task LostChangeUndoesNoOther() => TablePage.RunAsync(Items, Table, static async page =>
    {
        await RenameAsync(page, 0, "Fig");
        await RenameAsync(page, 1, "Saw");
        var showing = page.Shell.Commands.RunAsync(History);
        var dialog = await page.DialogAsync();
        page.Press(PhysicalKey.Tab);
        var session = (NativeSession)page.Section.Session;
        _ = await session.Undo.UndoAsync(session.Undo.Entries.Value[1], CancellationToken.None);
        await Interface.UntilAsync(() => Buttons(dialog) is [{ Content: Repeat }, _]);
        await Assert.That(Interface.NameOf((Button)Interface.Focused(page.View)!)).IsEqualTo("Close");
        page.Press(PhysicalKey.Enter);
        await showing;
        await Assert.That(await page.ReadAsync(Names)).IsEqualTo("Apple Saw Pear");
    });

    /// <summary>Lists the buttons that take a change back.</summary>
    /// <param name="dialog">History.</param>
    /// <returns>The buttons, for the newest change first.</returns>
    private static List<Button> Buttons(DialogLayer dialog)
    {
        var buttons = new List<Button>();
        foreach (var visual in dialog.GetVisualDescendants())
        {
            if (visual is Button { Content: "Undo" or Repeat } button)
            {
                buttons.Add(button);
            }
        }

        return buttons;
    }

    /// <summary>Changes a name and saves it.</summary>
    /// <param name="page">Page.</param>
    /// <param name="row">Row.</param>
    /// <param name="name">New name.</param>
    /// <returns>Completion of the save.</returns>
    private static async Task RenameAsync(TablePage page, int row, string name)
    {
        page.Select(row, "name");
        page.Type(name);
        page.Press(PhysicalKey.Enter);
        await page.SaveAsync();
    }
}
