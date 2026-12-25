// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Editing;
using ReactiveDB.UI.Tests.Views;
using ReactiveDB.UI.Views;
using ReactiveDB.UI.Views.Tables;

namespace ReactiveDB.UI.Tests.Features.Tables;

/// <summary>Tests what the user can do while pasted rows are still being read. The source answers when a test wants it to.</summary>
[NotInParallel]
public sealed class RunningChangeTests
{
    /// <summary>Rows of the table, which are several pages.</summary>
    private const int Total = 1000;

    /// <summary>Row outside the first page.</summary>
    private const int Distant = 700;

    /// <summary>Column with a text.</summary>
    private const string Name = "name";

    /// <summary>Text that a user types into the first row.</summary>
    private const string Typed = "typed";

    /// <summary>First name that the source has.</summary>
    private const string First = "name 0";

    /// <summary>Copied cells.</summary>
    private const string Copied = "new\nnew\nnew";

    /// <summary>Number of copied rows.</summary>
    private const int Pasted = 3;

    /// <summary>Message about changes that are being stored.</summary>
    private const string Saving = "The changes are being saved. Try again in a moment.";

    /// <summary>Message about a change that waits for its rows.</summary>
    private const string Busy = "The last change is still reading its rows. Try again in a moment, or undo it.";

    /// <summary>Beginning of the message after a save.</summary>
    private const string Saved = "Saved";

    /// <summary>Reason of a source that stores nothing.</summary>
    private const string Failure = "The source is busy.";

    /// <summary>Button that gives up the changes.</summary>
    private const string Discard = "Discard";

    /// <summary>A person, with a column whose values are chosen from a list.</summary>
    private const string Members = """
        CREATE TABLE people (id INTEGER PRIMARY KEY, name VARCHAR, member BOOLEAN);
        INSERT INTO people VALUES (1, 'Ada', true);
        """;

    /// <summary>Message after the running change was given up.</summary>
    private const string Canceled = "Canceled the change.";

    /// <summary>While a paste reads its rows, other changes are refused with a message, and saving stores the whole paste and nothing else.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task OtherChangesWait() => RunAsync(static async (page, session, editor) =>
    {
        var reading = await PasteAsync(page, session);
        page.Press(PhysicalKey.S, RawInputModifiers.Control);
        page.Select(0, Name);
        await RefusesAsync(page, () => page.Press(PhysicalKey.Digit0, RawInputModifiers.Control));
        await RefusesAsync(page, () => page.Type(Typed));
        await RefusesAsync(page, () => page.Press(PhysicalKey.Delete));
        await RefusesAsync(page, () => page.Press(PhysicalKey.Insert));
        await RefusesAsync(page, () => page.Press(PhysicalKey.V, RawInputModifiers.Control));
        await Assert.That(page.Text(0, Name)).IsEqualTo(First);
        reading.SetResult();
        await Interface.UntilAsync(() => page.Message.StartsWith(Saved, StringComparison.Ordinal) && !page.Section.IsChanged);
        await Assert.That(editor.Stored.Count).IsEqualTo(Pasted);
        await Assert.That(editor.Stored[0].Values[Name]).IsEqualTo("new");
        page.Type(Typed);
        page.Press(PhysicalKey.Enter);
        await Assert.That(page.Text(0, Name)).IsEqualTo(Typed);
    });

    /// <summary>The form does not take text while a paste reads its rows, says why, and takes it again afterwards.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task FormWaits() => RunAsync(static async (page, session, _) =>
    {
        var reading = await PasteAsync(page, session);
        page.Select(0, Name);
        page.Press(PhysicalKey.Enter, RawInputModifiers.Alt);
        var field = Field(page);
        await Assert.That(field.IsFocused).IsTrue();
        await RefusesAsync(page, () => page.Type(Typed));
        await RefusesAsync(page, () => page.Press(PhysicalKey.Backspace));
        await RefusesAsync(page, () => page.Press(PhysicalKey.Delete));
        await RefusesAsync(page, () => page.Press(PhysicalKey.V, RawInputModifiers.Control));
        await RefusesAsync(page, () => page.Press(PhysicalKey.Digit0, RawInputModifiers.Control));
        await Assert.That(field.Text).IsEqualTo(First);
        reading.SetResult();
        await Interface.UntilAsync(() => !field.IsReadOnly);
        page.Press(PhysicalKey.A, RawInputModifiers.Control);
        page.Type(Typed);
        page.Press(PhysicalKey.Tab);
        await Assert.That(page.Text(0, Name)).IsEqualTo(Typed);
    });

    /// <summary>A list of the form refuses a choice while a paste waits for its text, but it keeps the keyboard.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ListKeepsTheKeyboard() => TablePage.RunAsync(Members, "people", static async page =>
    {
        const string yes = "true";
        const string no = "false";
        page.Press(PhysicalKey.Enter, RawInputModifiers.Alt);
        var text = await CopyLateAsync(page);
        page.Select(0, Name);
        var list = Interface.Find<ComboBox>(Interface.Find<RowForm>(page.Section.View));
        await Assert.That(list.Focus()).IsTrue();
        page.Press(PhysicalKey.V, RawInputModifiers.Control);
        await RefusesAsync(page, () => page.Type(no));
        await RefusesAsync(page, () => list.SelectedItem = no);
        await Assert.That(list.SelectedItem as string).IsEqualTo(yes);
        text.SetResult(Typed);
        await Interface.UntilAsync(() => !page.Rows.IsChanging);
        await Assert.That(list.IsFocused).IsTrue();
        await Assert.That(page.Text(0, Name)).IsEqualTo(Typed);
        await Assert.That(page.Text(0, "member")).IsEqualTo(yes);
    });

    /// <summary>The button of an empty table waits for a paste as the key does.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task FirstRowWaits() => RunAsync(0, static async (page, _, _) =>
    {
        var text = await PasteLateAsync(page);
        var button = Interface.Find<Button>(page.Layout, static button => Equals(ToolTip.GetTip(button), "Add the first row (Insert)"));
        await RefusesAsync(page, () => Interface.Click(button));
        await Assert.That(page.Rows.HasChanges).IsFalse();
        text.SetResult("0\n1\n2");
        await Interface.UntilAsync(() => page.Rows.Rows.Count == Pasted);
    });

    /// <summary>Undo gives a paste up that still reads its rows. The edit before it stays, and the one that was taken back can still be repeated.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task UndoTakesTheRunningChange() => RunAsync(static async (page, session, editor) =>
    {
        await TypeAsync(page, 0);
        await TypeAsync(page, 1);
        page.Press(PhysicalKey.Z, RawInputModifiers.Control);
        var reading = await PasteAsync(page, session);
        await RefusesAsync(page, () => page.Press(PhysicalKey.Y, RawInputModifiers.Control));
        page.Press(PhysicalKey.Z, RawInputModifiers.Control);
        await Assert.That(page.Message).IsEqualTo(Canceled);
        await Assert.That(page.Text(0, Name)).IsEqualTo(Typed);
        page.Press(PhysicalKey.Y, RawInputModifiers.Control);
        await Assert.That(page.Text(1, Name)).IsEqualTo(Typed);
        await SaveAsync(page, reading);
        await Assert.That(editor.Stored.Count).IsEqualTo(1 + 1);
    });

    /// <summary>Undo removes a change whose rows arrived just before.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task UndoTakesTheChangeThatJustArrived() => RunAsync(static async (page, _, _) =>
    {
        var ending = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await TypeAsync(page, 0);
        page.Select(1, Name);
        var change = page.Section.ChangeAsync(async actions =>
        {
            await actions.SetAsync(null);
            await ending.Task;
        });
        await Assert.That(page.Text(1, Name)).IsEmpty();
        page.Press(PhysicalKey.Z, RawInputModifiers.Control);
        await change;
        await Assert.That(page.Message).IsEqualTo(Canceled);
        await Assert.That(page.Text(1, Name)).IsEqualTo("name 1");
        await Assert.That(page.Text(0, Name)).IsEqualTo(Typed);
        ending.SetResult();
    });

    /// <summary>Discarding the changes also gives a paste up that still reads its rows.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task DiscardTakesTheRunningChange() => RunAsync(static async (page, session, editor) =>
    {
        await TypeAsync(page, 0);
        await Interface.UntilAsync(() => page.Edits.IsVisible);
        var reading = await PasteAsync(page, session);
        page.Click(Discard);
        Interface.Click(await page.DialogAsync(), Discard);
        await page.ClosedAsync();
        await Interface.UntilAsync(() => !page.Section.IsChanged);
        await TypeAsync(page, 1);
        await SaveAsync(page, reading);
        await Assert.That(editor.Stored.Count).IsEqualTo(1);
    });

    /// <summary>A paste that the user gives up to close the page is not saved with the other changes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ClosingTakesTheRunningChange() => RunAsync(static async (page, session, editor) =>
    {
        await TypeAsync(page, 0);
        var reading = await PasteAsync(page, session);
        var closing = page.Section.CanCloseAsync().AsTask();
        var question = await page.DialogAsync();
        Interface.Click(question, "Close");
        await Interface.UntilAsync(() => page.Shell.Dialogs.IsOpen && !ReferenceEquals(Interface.Find<DialogLayer>(page.View), question));
        reading.SetResult();
        Interface.Click(await page.DialogAsync(), "Save");
        await Assert.That(await closing).IsTrue();
        await Assert.That(editor.Stored.Count).IsEqualTo(1);
    });

    /// <summary>A save that waited for a paste stores the other changes after the paste was given up, and the page stays open for it.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task WaitingSaveGoesOn() => RunAsync(static async (page, session, editor) =>
    {
        await TypeAsync(page, 0);
        var reading = await PasteAsync(page, session);
        page.Press(PhysicalKey.S, RawInputModifiers.Control);
        var closing = page.Section.CanCloseAsync().AsTask();
        Interface.Click(await page.DialogAsync(), "Close");
        await Assert.That(await closing).IsFalse();
        reading.SetResult();
        await Interface.UntilAsync(() => page.Message.StartsWith(Saved, StringComparison.Ordinal) && !page.Section.IsChanged);
        await Assert.That(editor.Stored.Count).IsEqualTo(1);
    });

    /// <summary>A paste goes to the cell that was current when the keys were pressed, although the other program gives the text later.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task PasteKeepsItsCell() => RunAsync(static async (page, _, _) =>
    {
        const int other = 5;
        var text = await PasteLateAsync(page);
        page.Select(other, Name);
        text.SetResult(Copied);
        await Interface.UntilAsync(() => !page.Rows.IsChanging);
        await Assert.That(page.Message).IsEqualTo("Pasted 3 rows.");
        await Assert.That(page.Text(1, Name)).IsEqualTo("new");
        await Assert.That(page.Text(other, Name)).IsEqualTo($"name {other}");
    });

    /// <summary>A paste does not go into the rows of another order, which arrived before the text.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task PasteDoesNotReachOtherRows() => RunAsync(static async (page, _, _) =>
    {
        var text = await PasteLateAsync(page);
        page.ClickHeader(Name);
        await page.SettleAsync();
        text.SetResult(Copied);
        await Interface.UntilAsync(() => !page.Rows.IsChanging);
        await Assert.That(page.Message).IsEqualTo("Other rows are shown now. Select the cell and paste again.");
        await Assert.That(page.Rows.HasChanges).IsFalse();
    });

    /// <summary>A paste of several rows does not go on when the rows were read again before the text arrived, because others can have come between them.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task PasteOfSeveralRowsNeedsTheSameRows() => RunAsync(static async (page, _, _) =>
    {
        var text = await PasteLateAsync(page);
        var version = page.Rows.Pages.Version;
        page.Press(PhysicalKey.F5);
        await Interface.UntilAsync(() => page.Rows.Pages.Version != version);
        text.SetResult(Copied);
        await Interface.UntilAsync(() => !page.Rows.IsChanging);
        await Assert.That(page.Message).IsEqualTo("Other rows are shown now. Select the cell and paste again.");
        await Assert.That(page.Rows.HasChanges).IsFalse();
    });

    /// <summary>A paste whose text does not arrive can be given up.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task UndoStopsWaitingForTheClipboard() => RunAsync(static async (page, _, _) =>
    {
        _ = await PasteLateAsync(page);
        page.Press(PhysicalKey.Z, RawInputModifiers.Control);
        await Assert.That(page.Message).IsEqualTo(Canceled);
        await TypeAsync(page, 0);
    });

    /// <summary>Every key that changes rows says that the changes are being saved.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task KeysWaitForTheSave() => RunAsync(static async (page, _, editor) =>
    {
        var storing = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await TypeAsync(page, 0);
        editor.Wait = storing.Task;
        page.Press(PhysicalKey.S, RawInputModifiers.Control);
        await Assert.That(page.Rows.IsSaving).IsTrue();
        await RefusesAsync(page, () => page.Press(PhysicalKey.Insert), Saving);
        await RefusesAsync(page, () => page.Press(PhysicalKey.Delete), Saving);
        foreach (var key in (PhysicalKey[])[PhysicalKey.Digit0, PhysicalKey.V, PhysicalKey.D, PhysicalKey.Delete, PhysicalKey.Z, PhysicalKey.Y, PhysicalKey.S])
        {
            await RefusesAsync(page, () => page.Press(key, RawInputModifiers.Control), Saving);
        }

        await RefusesAsync(page, () => page.Press(PhysicalKey.D, RawInputModifiers.Control | RawInputModifiers.Shift), Saving);
        storing.SetResult();
        await Interface.UntilAsync(() => page.Message.StartsWith(Saved, StringComparison.Ordinal) && !page.Section.IsChanged);
        await Assert.That(editor.Stored.Count).IsEqualTo(1);
    });

    /// <summary>A save that began while the user was asked about discarding goes on, and its changes stay when it fails.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task DiscardWaitsForTheSave() => RunAsync(static async (page, _, editor) =>
    {
        var storing = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await TypeAsync(page, 0);
        editor.Wait = storing.Task;
        await Interface.UntilAsync(() => page.Edits.IsVisible);
        var text = await PasteLateAsync(page);
        page.Press(PhysicalKey.S, RawInputModifiers.Control);
        page.Click(Discard);
        var question = await page.DialogAsync();
        text.SetResult(Typed);
        await Interface.UntilAsync(() => page.Rows.IsSaving);
        Interface.Click(question, Discard);
        await page.ClosedAsync();
        await Interface.UntilAsync(() => page.Message == Saving);
        storing.SetException(new InvalidOperationException(Failure));
        await Interface.UntilAsync(() => !page.Rows.IsSaving);
        await Assert.That($"{page.Text(0, Name)} {page.Text(1, Name)}").IsEqualTo($"{Typed} {Typed}");
    });

    /// <summary>The form does not take text while the changes are saved before the page closes, because it would be lost with the page.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ClosingLocksTheForm() => RunAsync(static async (page, _, editor) =>
    {
        var storing = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await TypeAsync(page, 0);
        page.Select(1, Name);
        page.Press(PhysicalKey.Enter, RawInputModifiers.Alt);
        var field = Field(page);
        editor.Wait = storing.Task;
        var closing = page.Section.CanCloseAsync().AsTask();
        Interface.Click(await page.DialogAsync(), "Save");
        await page.ClosedAsync();
        await Interface.UntilAsync(() => page.Rows.IsSaving);
        await Assert.That(field.IsReadOnly).IsTrue();
        await Assert.That(field.Focus()).IsTrue();
        await RefusesAsync(page, () => page.Press(PhysicalKey.Backspace), Saving);
        storing.SetResult();
        await Assert.That(await closing).IsTrue();
        await Assert.That(field.IsReadOnly).IsFalse();
        await Assert.That(editor.Stored.Count).IsEqualTo(1);
    });

    /// <summary>A new row stays selected when the stored rows are counted during a save that fails, so that the next text goes into it.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task FailedSaveKeepsTheNewRow() => Interface.RunAsync(static async view =>
    {
        const string key = "5000";
        var counted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var storing = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var editor = new PlainEditor { Wait = storing.Task };
        var page = await TablePage.OpenAsync(view, new SlowSession(Total) { Editor = editor, WaitCount = counted.Task }, new(CatalogKind.Table, SlowSession.Table, null));
        page.Press(PhysicalKey.Insert);
        page.Type(key);
        page.Press(PhysicalKey.Tab);
        page.Press(PhysicalKey.S, RawInputModifiers.Control);
        await Interface.UntilAsync(() => page.Rows.IsSaving);
        counted.SetResult();
        await Interface.UntilAsync(() => page.Rows.Pages.Count == Total);
        storing.SetException(new InvalidOperationException(Failure));
        await Interface.UntilAsync(() => !page.Rows.IsSaving);
        await Interface.UntilAsync(() => page.Grid.Current is { Row: Total });
        page.Type(Typed);
        page.Press(PhysicalKey.Enter);
        await Assert.That(page.Text(Total, Name)).IsEqualTo(Typed);
        await Assert.That(page.Text(Total, "id")).IsEqualTo(key);
    });

    /// <summary>A save that the source refuses leaves the keyboard in the search box to which the user has gone, and selects the row.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RefusedSaveLeavesTheKeyboard() => RunAsync(static async (page, _, editor) =>
    {
        var storing = await StartSaveAsync(page, editor);
        page.Select(1 + 1, Name);
        page.Press(PhysicalKey.F, RawInputModifiers.Control | RawInputModifiers.Shift);
        await Assert.That(FocusFinder.IsWithin(page.Layout.Find)).IsTrue();
        page.Press(PhysicalKey.ArrowLeft);
        storing.SetException(new RowChangeException(Failure) { Column = Name });
        await Interface.UntilAsync(() => !page.Rows.IsSaving);
        await Assert.That(page.Grid.Current).IsEqualTo((0, page.Rows.IndexOf(Name)));
        await Assert.That(FocusFinder.IsWithin(page.Layout.Find)).IsTrue();
        page.Type(Name);
        await Assert.That(page.Layout.Find.Text).IsEqualTo(Name);
        await Assert.That(page.Text(0, Name)).IsEqualTo(Typed);
    });

    /// <summary>A save that the source refuses does not take the row to which the user has gone. The message tells how to reach the refused one.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RefusedSaveLeavesTheRow() => RunAsync(static async (page, _, editor) =>
    {
        var storing = await StartSaveAsync(page, editor);
        page.Press(PhysicalKey.ArrowDown);
        page.Press(PhysicalKey.ArrowDown);
        var chosen = page.Grid.Current;
        storing.SetException(new RowChangeException(Failure) { Column = Name });
        await Interface.UntilAsync(() => !page.Rows.IsSaving);
        await Interface.ReportsAsync(page.Shell.Work, "Save again to go to it.");
        await Assert.That(page.Grid.Current).IsEqualTo(chosen);
        await page.SaveAsync();
        await Assert.That(page.Grid.Current).IsEqualTo((0, page.Rows.IndexOf(Name)));
    });

    /// <summary>The next row can be added as soon as the changes are saved, although the numbers of rows in the list of tables are still being read.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task NextRowDoesNotWaitForTheList() => RunAsync(static async (page, session, _) =>
    {
        var listing = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        page.Press(PhysicalKey.Insert);
        page.Type($"{Total}");
        page.Press(PhysicalKey.Enter);
        session.WaitList = listing.Task;
        page.Press(PhysicalKey.S, RawInputModifiers.Control);
        await Interface.UntilAsync(() => page.Message.StartsWith(Saved, StringComparison.Ordinal) && !page.Section.IsChanged);
        await Interface.UntilAsync(() => !page.Rows.IsSaving);
        page.Press(PhysicalKey.Insert);
        await Assert.That(page.Rows.HasChanges).IsTrue();
        listing.SetResult();
    });

    /// <summary>Runs a check with a table whose changes are remembered.</summary>
    /// <param name="check">Check.</param>
    /// <returns>Completion of the check.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static Task RunAsync(Func<TablePage, SlowSession, PlainEditor, Task> check) => RunAsync(Total, check);

    /// <summary>Runs a check with a table whose changes are remembered.</summary>
    /// <param name="total">Number of rows.</param>
    /// <param name="check">Check.</param>
    /// <returns>Completion of the check.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static Task RunAsync(int total, Func<TablePage, SlowSession, PlainEditor, Task> check) => Interface.RunAsync(async view =>
    {
        var editor = new PlainEditor();
        var table = SlowSession.Definition();
        var session = new SlowSession(total) { Editor = editor, Describe = () => Task.FromResult(table with { Item = table.Item with { Rows = total } }) };
        await check(await TablePage.OpenAsync(view, session, new(CatalogKind.Table, SlowSession.Table, null)), session, editor);
    });

    /// <summary>Changes the first row and saves it. The source answers when the test wants it.</summary>
    /// <param name="page">Page.</param>
    /// <param name="editor">Stores the changes.</param>
    /// <returns>Completes the save.</returns>
    private static async Task<TaskCompletionSource> StartSaveAsync(TablePage page, PlainEditor editor)
    {
        var storing = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        editor.Wait = storing.Task;
        page.Select(0, Name);
        page.Type(Typed);
        page.Press(PhysicalKey.Enter);
        page.Press(PhysicalKey.S, RawInputModifiers.Control);
        await Interface.UntilAsync(() => page.Rows.IsSaving);
        return storing;
    }

    /// <summary>Finds the input of the name in the form.</summary>
    /// <param name="page">Page.</param>
    /// <returns>The input.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static TextBox Field(TablePage page) =>
        Interface.Find<TextBox>(Interface.Find<RowForm>(page.Section.View), static box => AutomationProperties.GetName(box) == Name);

    /// <summary>Pastes into rows that are not in memory. They are read when the test wants it.</summary>
    /// <param name="page">Page.</param>
    /// <param name="session">Source.</param>
    /// <returns>Completes the reading.</returns>
    private static async Task<TaskCompletionSource> PasteAsync(TablePage page, SlowSession session)
    {
        var reading = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        session.Wait = reading.Task;
        page.Select(Distant, Name);
        await TopLevel.GetTopLevel(page.View)!.Clipboard!.SetTextAsync(Copied);
        page.Press(PhysicalKey.V, RawInputModifiers.Control);
        await Assert.That(page.Rows.IsChanging).IsTrue();
        return reading;
    }

    /// <summary>Pastes into the second row before the other program gives the text.</summary>
    /// <param name="page">Page.</param>
    /// <returns>Gives the text.</returns>
    private static async Task<TaskCompletionSource<string>> PasteLateAsync(TablePage page)
    {
        var text = await CopyLateAsync(page);
        page.Select(1, Name);
        page.Press(PhysicalKey.V, RawInputModifiers.Control);
        await Assert.That(page.Rows.IsChanging).IsTrue();
        return text;
    }

    /// <summary>Copies a text that the other program gives later.</summary>
    /// <param name="page">Page.</param>
    /// <returns>Gives the text.</returns>
    private static async Task<TaskCompletionSource<string>> CopyLateAsync(TablePage page)
    {
        var text = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        await TopLevel.GetTopLevel(page.View)!.Clipboard!.SetDataAsync(new LateText(text.Task));
        return text;
    }

    /// <summary>Checks that an action changes nothing and that a message says why.</summary>
    /// <param name="page">Page.</param>
    /// <param name="act">Action.</param>
    /// <param name="message">Expected message.</param>
    /// <returns>Completion of the check.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static Task RefusesAsync(TablePage page, Action act, string message = Busy) => page.SaysAsync(act, message);

    /// <summary>Types a name.</summary>
    /// <param name="page">Page.</param>
    /// <param name="row">Row.</param>
    /// <returns>Completion of the check.</returns>
    private static async Task TypeAsync(TablePage page, int row)
    {
        page.Select(row, Name);
        page.Type(Typed);
        page.Press(PhysicalKey.Enter);
        await Assert.That(page.Text(row, Name)).IsEqualTo(Typed);
    }

    /// <summary>Lets the source answer and saves.</summary>
    /// <param name="page">Page.</param>
    /// <param name="reading">Completes the reading.</param>
    /// <returns>Completion of the save.</returns>
    private static async Task SaveAsync(TablePage page, TaskCompletionSource reading)
    {
        reading.SetResult();
        await Interface.UntilAsync(() => page.Text(Distant, Name).Length != 0);
        await page.SaveAsync();
        await Interface.UntilAsync(() => !page.Section.IsChanged);
    }
}
