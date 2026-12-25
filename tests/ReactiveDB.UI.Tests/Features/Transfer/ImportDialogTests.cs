// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Transfer;
using ReactiveDB.UI.Features.Transfer;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;
using ReactiveDB.UI.Tests.Data;
using ReactiveDB.UI.Tests.Features.Tables;
using ReactiveDB.UI.Tests.Views;
using ReactiveDB.UI.Views;
using ReactiveDB.UI.Views.Transfer;

namespace ReactiveDB.UI.Tests.Features.Transfer;

/// <summary>Checks the import dialog with the keyboard.</summary>
public sealed class ImportDialogTests
{
    /// <summary>Button that takes the text of the clipboard.</summary>
    private const string Paste = "Paste";

    /// <summary>Accessible name of the delimiter.</summary>
    private const string Delimiter = "Character between fields";

    /// <summary>Accessible name of the path.</summary>
    private const string Paths = "File or folder";

    /// <summary>Accessible name of the pasted text.</summary>
    private const string Pasted = "Pasted text";

    /// <summary>Accessible name of a renamed column.</summary>
    private const string CityName = "Name for city";

    /// <summary>Existing table.</summary>
    private const string Items = "items";

    /// <summary>Button that starts the import.</summary>
    private const string Import = "Import";

    /// <summary>Beginning of the text without a file.</summary>
    private const string Empty = "Choose a file";

    /// <summary>Title of the preview of one row.</summary>
    private const string OneRow = "1 row as it will be stored";

    /// <summary>Existing table with its rows.</summary>
    private const string ItemsSql = "CREATE TABLE items (id INTEGER PRIMARY KEY, name VARCHAR); INSERT INTO items VALUES (1, 'one'), (2, 'two');";

    /// <summary>Widths and heights that the dialog supports.</summary>
    private static readonly (double Width, double Height)[] Sizes = [(640, 420), (1024, 700), (1920, 1080)];

    /// <summary>Reads a file with a wrong and then a right option, renames a column and lists a damaged row.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task NewTableIsCreated() => Interface.RunWithFilesAsync(static async (view, directory) =>
    {
        var path = directory.File("cities 2026.csv");
        await File.WriteAllTextAsync(path, "id;city;people\n1;Bern;134000\n2;Zug;x\n3;Chur;38000\n");
        var (session, command) = await OpenAsync(view, null);
        FormKeys.Enter(view, Paths, path);
        await Interface.UntilAsync(() => FormKeys.Shows(view, "as they will be stored"));
        foreach (var (width, height) in Sizes)
        {
            Interface.Resize(view, width, height);
            await Assert.That(LayoutCheck.Problems(view)).IsEmpty();
        }

        FormKeys.Enter(view, Delimiter, ",");
        await Interface.UntilAsync(() => FormKeys.Shows(view, "3 rows as they will be stored") && !Has(view, CityName));
        FormKeys.Enter(view, Delimiter, ";");
        await Interface.UntilAsync(() => Has(view, CityName));
        FormKeys.Enter(view, CityName, "town");
        FormKeys.Enter(view, "Type of people", "INTEGER");
        await Interface.UntilAsync(() => FormKeys.Shows(view, "1 of the first 3 rows does not fit"));
        Interface.Click(view.Shell.Dialogs, Import);
        await Interface.UntilAsync(() => FormKeys.Shows(view, "Nothing was imported"));
        FormKeys.Choose(view, "Rows that do not fit", "Leave");
        Interface.Click(view.Shell.Dialogs, Import);
        await Interface.UntilAsync(() => FormKeys.Shows(view, "2 rows stored, 1 row left out."));
        Interface.Press(view, PhysicalKey.Escape);
        await command;
        await Assert.That(await SessionReader.TextAsync(session, "SELECT id, town, people FROM cities_2026 ORDER BY id")).IsEqualTo("1|Bern|134000;3|Chur|38000");
        await Assert.That(view.Shell.Pages.Current!.Item!.Name).IsEqualTo("cities_2026");
    });

    /// <summary>The rows of an earlier file cannot be stored while another one is opened, also after the choices for the earlier file were changed.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task OtherFileForgetsTheRows() => Interface.RunWithFilesAsync(static async (view, directory) =>
    {
        var (one, two) = (directory.File("one.csv"), directory.File("two.csv"));
        await File.WriteAllTextAsync(one, "id;name\n1;Pen\n");
        await File.WriteAllTextAsync(two, "id;name\n5;Ink\n6;Cap\n");
        var (_, command) = await OpenAsync(view, null);
        FormKeys.Enter(view, Paths, one);
        await Interface.UntilAsync(() => FormKeys.Shows(view, OneRow));
        var store = Interface.Find<StorePanel>(view.Shell.Dialogs);
        var path = Interface.Find<TextBox>(view.Shell.Dialogs, static box => AutomationProperties.GetName(box) == Paths);
        var delimiter = Interface.Find<ComboBox>(view.Shell.Dialogs, static box => AutomationProperties.GetName(box) == Delimiter);
        var destination = Interface.Find<ComboBox>(view.Shell.Dialogs, static box => AutomationProperties.GetName(box) == "Into");
        var before = HasRows(store);

        // The rows of the other file need this thread, which is busy until the last of these lines. So they cannot arrive earlier, however slow the computer is.
        path.Text = two;
        path.RaiseEvent(new TextChangedEventArgs(TextBox.TextChangedEvent));
        var opening = HasRows(store) || store.Ready.Value;
        (delimiter.Text, destination.SelectedIndex) = (",", 1);
        var changed = HasRows(store) || store.Ready.Value;
        await Assert.That(before).IsTrue();
        await Assert.That(opening).IsFalse();
        await Assert.That(changed).IsFalse();
        await Interface.UntilAsync(() => store.Ready.Value && HasRows(store));
        await Assert.That(store.CreatePlan().Rows.Name).Contains("two");
        Interface.Press(view, PhysicalKey.Escape);
        await command;
    });

    /// <summary>A table whose rows are stored after the user has continued with something else does not open, and the list of the rows that were left out takes no key.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task LateRowsLeaveTheKeyboard() => Interface.RunAsync(static async view =>
    {
        var shell = view.Shell;
        var (session, command) = await OpenAsync(view, Items);
        Interface.Click(shell.Dialogs, Paste);
        await Interface.UntilAsync(() => Has(view, Pasted));
        FormKeys.Enter(view, Pasted, "id,name\n8,eight\nx,wrong\n");
        await Interface.UntilAsync(() => FormKeys.Shows(view, "1 of the first 2 rows does not fit"));
        FormKeys.Choose(view, "Rows that do not fit", "Leave");
        var page = shell.Pages.Current;
        Interface.ContinueAfterDialogs(shell);
        Interface.Click(shell.Dialogs, Import);
        await FormKeys.StaysAsync(view, "1 row stored, 1 row left out.");
        await Assert.That(shell.Pages.Current).IsSameReferenceAs(page);
        Interface.Click(shell.Dialogs, "Close");
        await command;
        await Assert.That(await SessionReader.TextAsync(session, "SELECT name FROM items WHERE id = 8")).IsEqualTo("eight");
    });

    /// <summary>A file that is still being read is forgotten when the path is changed to a file that does not exist, or removed.</summary>
    /// <param name="name">Name of the other file, or an empty string for no path.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [Arguments("missing.csv")]
    [Arguments("")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task OtherPathStopsReading(string name) => Interface.RunWithFilesAsync(async (view, directory) =>
    {
        var path = directory.File("one.csv");
        await File.WriteAllTextAsync(path, "id;name\n1;Pen\n");
        var (_, command) = await OpenAsync(view, null);
        FormKeys.Enter(view, Paths, path);
        await Interface.UntilAsync(() => FormKeys.Shows(view, OneRow));
        var store = Interface.Find<StorePanel>(view.Shell.Dialogs);
        var gate = new TaskCompletionSource<RawRows>(TaskCreationOptions.RunContinuationsAsynchronously);
        var started = new TaskCompletionSource<CancellationToken>(TaskCreationOptions.RunContinuationsAsynchronously);
        store.Load(
            token =>
            {
                started.SetResult(token);
                return gate.Task;
            },
            null);
        var reading = await started.Task;
        FormKeys.Enter(view, Paths, name.Length == 0 ? string.Empty : directory.File(name));
        await Assert.That(reading.IsCancellationRequested).IsTrue();
        gate.SetCanceled(CancellationToken.None);
        Interface.Press(view, PhysicalKey.Escape);
        await command;
    });

    /// <summary>A long column name stays on one line, so that every column takes the same space.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task LongNamesStayOnOneLine() => Interface.RunWithFilesAsync(static async (view, directory) =>
    {
        const string name = "The name of this column is so long that it does not fit into the list, however wide the window is and whatever the size of the letters";
        var path = directory.File("long.csv");
        await File.WriteAllTextAsync(path, $"id;{name}\n1;Bern\n");
        var (_, command) = await OpenAsync(view, null);
        FormKeys.Enter(view, Paths, path);
        await Interface.UntilAsync(() => FormKeys.Shows(view, "as it will be stored"));
        var list = Interface.Find<MappingList>(view);
        var expected = Interface.Find<TextBlock>(list, static label => label.Text == "id").Bounds.Height;
        await Assert.That(Interface.Find<TextBlock>(list, static label => label.Text == name).Bounds.Height).IsEqualTo(expected);
        Interface.Press(view, PhysicalKey.Escape);
        await command;
    });

    /// <summary>Updates an existing table with pasted text, and asks before all of its rows are replaced.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ExistingTableIsUpdated() => Interface.RunAsync(static async view =>
    {
        const string stored = "SELECT id, name FROM items ORDER BY id";
        var (session, command) = await OpenAsync(view, Items);
        Interface.Click(view.Shell.Dialogs, Paste);
        await Interface.UntilAsync(() => Has(view, Pasted));
        FormKeys.Enter(view, Pasted, "ID,Name\n2,zwei\n3,drei\n");
        await Interface.UntilAsync(() => FormKeys.Shows(view, "2 rows as they will be stored"));
        FormKeys.Choose(view, "Rows", "Update");
        Interface.Click(view.Shell.Dialogs, Import);
        await command;
        await Assert.That(await SessionReader.TextAsync(session, stored)).IsEqualTo("1|one;2|zwei;3|drei");
        command = view.Shell.Commands.RunAsync(CommandIds.Import, new(view.Shell, session, view.Shell.Explorer.FindTable(session, Items)));
        await Interface.UntilAsync(() => FormKeys.Shows(view, Empty));
        Interface.Click(view.Shell.Dialogs, Paste);
        await Interface.UntilAsync(() => Has(view, Pasted));
        FormKeys.Enter(view, Pasted, "id,name\n9,nine\n");
        await Interface.UntilAsync(() => FormKeys.Shows(view, OneRow));
        FormKeys.Choose(view, "Rows", "Replace");
        Interface.Click(view.Shell.Dialogs, Import);
        await Interface.UntilAsync(() => FormKeys.Shows(view, "Replace the rows of items?"));
        Interface.Click(view.Shell.Dialogs, "Replace");
        await command;
        await Assert.That(await SessionReader.TextAsync(session, stored)).IsEqualTo("9|nine");
        await Assert.That(((NativeSession)session).Undo.Entries.Value.Count).IsEqualTo(1 + 1);
    });

    /// <summary>A page that shows the table already has the new rows after an import, and the earlier ones after it was undone.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task OpenPageShowsImportedRows() => TablePage.RunAsync(ItemsSql, Items, static async page =>
    {
        const string name = "name";
        const string changed = "one zwei";
        var view = page.View;
        var command = page.Shell.Commands.RunAsync(CommandIds.Import, new(page.Shell, page.Section.Session, page.Section.Item));
        await Interface.UntilAsync(() => FormKeys.Shows(view, Empty));
        Interface.Click(page.Shell.Dialogs, Paste);
        await Interface.UntilAsync(() => Has(view, Pasted));
        FormKeys.Enter(view, Pasted, "id,name\n2,zwei\n");
        await Interface.UntilAsync(() => FormKeys.Shows(view, OneRow));
        FormKeys.Choose(view, "Rows", "Update");
        Interface.Click(page.Shell.Dialogs, Import);
        await command;
        await Interface.UntilAsync(() => page.Texts(name) == changed);
        await page.Shell.Commands.RunAsync("undo-change", new(page.Shell, page.Section.Session, page.Section.Item));
        await Interface.UntilAsync(() => page.Texts(name) == "one two");
    });

    /// <summary>The dialog shows what belongs to the latest input: a typed path replaces pasted text, and a wrong path or option removes the earlier columns.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task LatestInputIsShown() => Interface.RunWithFilesAsync(static async (view, directory) =>
    {
        const string firstName = "Name for first";
        var path = directory.File("towns.csv");
        await File.WriteAllTextAsync(path, "id,city\n1,Bern\n");
        var (_, command) = await OpenAsync(view, null);
        Interface.Press(view, PhysicalKey.Tab);
        await Assert.That(Interface.NameOf((Button)Interface.Focused(view)!)).IsEqualTo("Files…");
        Interface.Click(view.Shell.Dialogs, Paste);
        await Interface.UntilAsync(() => Has(view, Pasted));
        FormKeys.Enter(view, Pasted, "first,second\n1,2\n");
        await Interface.UntilAsync(() => Has(view, firstName));
        FormKeys.Enter(view, Paths, path);
        await Interface.UntilAsync(() => Has(view, CityName));
        await Assert.That(Has(view, Pasted)).IsFalse();
        FormKeys.Enter(view, Delimiter, ",;");
        await Interface.UntilAsync(() => FormKeys.Shows(view, "Enter one character between the fields, or Tab."));
        await Assert.That(Has(view, CityName)).IsFalse();
        FormKeys.Enter(view, Delimiter, ",");
        await Interface.UntilAsync(() => Has(view, CityName));
        FormKeys.Enter(view, Paths, directory.File("missing.csv"));
        await Interface.UntilAsync(() => FormKeys.Shows(view, "does not exist."));
        await Assert.That(Has(view, CityName)).IsFalse();
        await Assert.That(Has(view, Delimiter)).IsFalse();
        await File.WriteAllTextAsync(path, string.Empty);
        FormKeys.Enter(view, Paths, path);
        await Interface.UntilAsync(() => FormKeys.Shows(view, "There are no rows to import."));
        Interface.Press(view, PhysicalKey.Escape);
        await command;
    });

    /// <summary>The table of the chosen schema opens after the import, although another schema has one with the same name.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task TableOfTheSchemaOpens() => Interface.RunWithFilesAsync(static async (view, directory) =>
    {
        var path = directory.File("items.csv");
        await File.WriteAllTextAsync(path, "id,city\n1,Bern\n");
        var (session, command) = await OpenAsync(view, null);
        _ = await session.ExecuteAsync("CREATE SCHEMA other", CancellationToken.None);
        FormKeys.Enter(view, Paths, path);
        await Interface.UntilAsync(() => Has(view, CityName));
        FormKeys.Enter(view, "Schema", "other");
        Interface.Click(view.Shell.Dialogs, Import);
        await command;
        await Assert.That(view.Shell.Pages.Current!.Item!.Schema).IsEqualTo("other");
    });

    /// <summary>Offers to import a dropped file into the selected database, or to open it.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task DroppedFileIsImported() => Interface.RunWithFilesAsync(static async (view, directory) =>
    {
        var path = directory.File("dropped.csv");
        await File.WriteAllTextAsync(path, "id,name\n1,one\n");
        var shell = view.Shell;
        var (session, command) = await OpenAsync(view, null);
        Interface.Press(view, PhysicalKey.Escape);
        await command;
        shell.OpenEditor!(session, string.Empty, null);
        command = shell.DropFiles!([path]);
        await Interface.UntilAsync(() => FormKeys.Shows(view, OneRow));
        Interface.Click(shell.Dialogs, Import);
        await command;
        await Assert.That(await SessionReader.TextAsync(session, "SELECT id, name FROM dropped")).IsEqualTo("1|one");
        command = shell.DropFiles([path]);
        await Interface.UntilAsync(() => shell.Dialogs.IsOpen);
        Interface.Click(shell.Dialogs, "Open separately");
        await command;
        await Assert.That(shell.Sources.Items.Count).IsEqualTo(1 + 1);
    });

    /// <summary>Opens a database with a table and shows the dialog.</summary>
    /// <param name="view">Main view.</param>
    /// <param name="table">Selected table, or null.</param>
    /// <returns>Database and command.</returns>
    private static async Task<(IDataSession Session, Task Command)> OpenAsync(MainView view, string? table)
    {
        var shell = view.Shell;
        var session = SourceFactory.CreateMemory(1);
        _ = await session.ExecuteAsync(ItemsSql, CancellationToken.None);
        await shell.Sources.AddAsync(session, null);
        await Interface.UntilAsync(() => shell.Explorer.FindTable(session, Items) is not null);
        var command = shell.Commands.RunAsync(CommandIds.Import, new(shell, session, table is null ? null : shell.Explorer.FindTable(session, table)));
        await Interface.UntilAsync(() => FormKeys.Shows(view, Empty));
        return (session, command);
    }

    /// <summary>Reports whether the dialog would store rows.</summary>
    /// <param name="store">Destination of the rows.</param>
    /// <returns>Whether it has rows, although the other choices can still be incomplete.</returns>
    private static bool HasRows(StorePanel store)
    {
        try
        {
            _ = store.CreatePlan();
            return true;
        }
        catch (InputException error)
        {
            return !error.Message.StartsWith("Choose the data", StringComparison.Ordinal);
        }
    }

    /// <summary>Reports whether an input is visible.</summary>
    /// <param name="view">Main view.</param>
    /// <param name="name">Accessible name.</param>
    /// <returns>Whether it is visible.</returns>
    private static bool Has(MainView view, string name)
    {
        foreach (var visual in view.Shell.Dialogs.GetVisualDescendants())
        {
            if (visual is Control { IsEffectivelyVisible: true } control && AutomationProperties.GetName(control) == name)
            {
                return true;
            }
        }

        return false;
    }
}
