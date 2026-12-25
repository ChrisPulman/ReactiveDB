// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.Input;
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
        var showing = page.Shell.Commands.RunAsync("undo-history");
        var dialog = await page.DialogAsync();
        await Assert.That(string.Join('\n', LayoutCheck.Problems(dialog))).IsEmpty();
        Interface.Click(Interface.Find<Button>(dialog, static button => Equals(button.Content, "Repeat")));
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
        await Assert.That(await page.ReadAsync("SELECT name FROM items ORDER BY id")).IsEqualTo("later Saw Pear");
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
        var showing = page.Shell.Commands.RunAsync("undo-history");
        var dialog = await page.DialogAsync();
        _ = Interface.Find<TextBlock>(dialog, static text => text.Text == "Nothing was changed yet.");
        page.Press(PhysicalKey.Escape);
        await showing;
        await RenameAsync(page, 1, "Vase");
        await Assert.That(page.Shell.Commands.Find(UndoChange)!.Applies(page.Shell.Target)).IsTrue();
    });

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
