// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Features.Queries;
using ReactiveDB.UI.Features.Transfer;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.Tests.Data;
using ReactiveDB.UI.Tests.Views;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Tests.Features.Transfer;

/// <summary>Checks the comparison page with the keyboard.</summary>
public sealed class ComparePageTests
{
    /// <summary>Command that opens the form.</summary>
    private const string Compare = "compare-data";

    /// <summary>Button that starts the comparison.</summary>
    private const string CompareButton = "Compare";

    /// <summary>Button that starts the comparison again.</summary>
    private const string Again = "Compare again";

    /// <summary>Button that stops the comparison, or closes a form.</summary>
    private const string Cancel = "Cancel";

    /// <summary>Type of the price, which shows that the columns are listed.</summary>
    private const string PriceType = "DECIMAL(10,2)";

    /// <summary>Compared table.</summary>
    private const string Stock = "stock";

    /// <summary>Number of the second database in memory.</summary>
    private const int TargetNumber = 2;

    /// <summary>Columns at the start of the list whose choice changes, so that the second one becomes the key.</summary>
    private const int KeyColumns = 2;

    /// <summary>Lists of columns in the settings.</summary>
    private const int ColumnLists = 2;

    /// <summary>Position of the changed cells.</summary>
    private const int PriceColumn = 3;

    /// <summary>Text while the form waits for the columns.</summary>
    private const string Ready = "Columns to compare";

    /// <summary>Filters after both tables were compared.</summary>
    private const string Differences = "Only left: 1, Only right: 1, Changed: 1";

    /// <summary>Button that changes a side.</summary>
    private const string Equalize = "Make equal…";

    /// <summary>Button of the form that asks for the changed side.</summary>
    private const string Next = "Continue";

    /// <summary>Field with the side that is changed.</summary>
    private const string Side = "Table to change";

    /// <summary>First table.</summary>
    private const string Left = "CREATE TABLE stock (id INTEGER PRIMARY KEY, name VARCHAR, price DECIMAL(10,2)); INSERT INTO stock VALUES (1, 'one', 1), (2, 'two', 2), (3, 'three', 3)";

    /// <summary>Second table.</summary>
    private const string Right = """
        CREATE TABLE stock (id INTEGER PRIMARY KEY, name VARCHAR, price DECIMAL(10,2), extra INTEGER);
        INSERT INTO stock VALUES (2, 'two', 2.5, 1), (3, 'three', 3, 1), (4, 'four', 4, 1);
        """;

    /// <summary>Two tables whose rows are all different.</summary>
    private const string ManyRows = """
        CREATE TABLE stock (id INTEGER PRIMARY KEY, name VARCHAR);
        CREATE TABLE store (id INTEGER PRIMARY KEY, name VARCHAR);
        INSERT INTO stock SELECT i, 'part ' || i FROM range(30000) AS t(i);
        INSERT INTO store SELECT i, 'item ' || i FROM range(30000) AS t(i);
        """;

    /// <summary>Reads the second table.</summary>
    private const string All = "SELECT id, name, price, extra FROM stock ORDER BY id";

    /// <summary>Widths and heights that the page supports.</summary>
    private static readonly (double Width, double Height)[] Sizes = [(640, 420), (1024, 700), (1280, 860), (1920, 1080)];

    /// <summary>Compares two tables, filters the list, makes the second table equal and takes it back.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task TablesAreComparedAndMadeEqual() => Interface.RunAsync(static async view =>
    {
        var shell = view.Shell;
        var (source, target) = (SourceFactory.CreateMemory(1), SourceFactory.CreateMemory(TargetNumber));
        _ = await source.ExecuteAsync(Left, CancellationToken.None);
        _ = await target.ExecuteAsync(Right, CancellationToken.None);
        var other = SourceFactory.CreateMemory(TargetNumber + 1);
        _ = await other.ExecuteAsync("CREATE TABLE people (id INTEGER PRIMARY KEY)", CancellationToken.None);
        await shell.Sources.AddAsync(source, null);
        await shell.Sources.AddAsync(other, null);
        await shell.Sources.AddAsync(target, null);
        await Interface.UntilAsync(() => shell.Explorer.FindTable(target, Stock) is not null);

        var command = shell.Commands.RunAsync(Compare, new(shell, source, new(CatalogKind.Table, Stock), null));
        await Interface.UntilAsync(() => FormKeys.Shows(view, Ready) && HasColumns(view));
        await CheckLayoutAsync(view, shell.Dialogs);
        Interface.Click(shell.Dialogs, CompareButton);
        await command;
        var page = shell.Pages.Current!;
        await ShowsAsync(page, Differences);
        await CheckLayoutAsync(view, page.View);
        var grid = Interface.Find<ResultGrid>(page.View);
        await Assert.That(await SessionReader.TextAsync(grid.Source!.ScanAsync(0, grid.Source.Count, CancellationToken.None)))
            .IsEqualTo("Only left|1|one|1.00;Changed|2|two|2.00 → 2.50;Only right|4|four|4.00");
        await Assert.That(grid.Marks!.Cell(1, PriceColumn)).IsEqualTo(CellMark.Changed);
        await Assert.That(grid.Marks.Row(TargetNumber)).IsEqualTo(RowMark.New);

        var filter = Interface.Find<ToggleButton>(page.View, static button => button.Content is string text && text.StartsWith("Only right", StringComparison.Ordinal));
        _ = filter.Focus();
        Interface.Press(view, PhysicalKey.Space);
        await Assert.That(grid.Source.Count).IsEqualTo(TargetNumber);
        await EqualizeAsync(view, page);
        await ShowsAsync(page, "Only left: 0, Only right: 1, Changed: 0");
        await Assert.That(await SessionReader.TextAsync(target, All)).IsEqualTo("1|one|1.00|NULL;2|two|2.00|1;3|three|3.00|1;4|four|4.00|1");

        Interface.Click(page.View, "Undo the change");
        await ShowsAsync(page, Differences);
        await Assert.That(await SessionReader.TextAsync(target, All)).IsEqualTo("2|two|2.50|1;3|three|3.00|1;4|four|4.00|1");

        _ = await target.ExecuteAsync("DELETE FROM stock WHERE id = 4", CancellationToken.None);
        _ = grid.Focus();
        Interface.Press(view, PhysicalKey.F5);
        await ShowsAsync(page, "Only left: 1, Only right: 0, Changed: 1");
        await Assert.That(((IRowsOwner)page).Offer!.Rows!.Count).IsEqualTo(TargetNumber);
        var closing = shell.Sources.CloseAsync(target);
        await Interface.UntilAsync(() => FormKeys.Shows(view, "Discard memory 2?"));
        Interface.Click(shell.Dialogs, "Discard memory 2");
        await Assert.That(await closing).IsTrue();
        await Interface.UntilAsync(() => shell.Pages.Current != page);
    });

    /// <summary>The question before a table is made equal takes no key when the user has continued with something else while the differences were read.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task LateQuestionTakesNoKey() => Interface.RunAsync(static async view =>
    {
        var shell = view.Shell;
        var (source, target) = (SourceFactory.CreateMemory(1), SourceFactory.CreateMemory(TargetNumber));
        _ = await source.ExecuteAsync(Left, CancellationToken.None);
        _ = await target.ExecuteAsync(Right, CancellationToken.None);
        await shell.Sources.AddAsync(source, null);
        await shell.Sources.AddAsync(target, null);
        await Interface.UntilAsync(() => shell.Explorer.FindTable(target, Stock) is not null);
        var command = shell.Commands.RunAsync(Compare, new(shell, source, new(CatalogKind.Table, Stock), null));
        await Interface.UntilAsync(() => FormKeys.Shows(view, Ready) && FormKeys.Shows(view, PriceType));
        Interface.Click(shell.Dialogs, CompareButton);
        await command;
        var page = shell.Pages.Current!;
        await Interface.UntilAsync(() => Text(page) == Differences);
        Interface.Click(page.View, Equalize);
        await Interface.UntilAsync(() => FormKeys.Shows(view, Side));
        using var typing = Interface.ContinueDuring(shell, "Reading 3 differences");
        Interface.Click(shell.Dialogs, Next);
        await FormKeys.StaysAsync(view, "Either all of it is stored or nothing.");
        Interface.Click(shell.Dialogs, Cancel);
        await Interface.UntilAsync(() => !shell.Dialogs.IsOpen);
        await Assert.That(await SessionReader.TextAsync(target, All)).IsEqualTo("2|two|2.50|1;3|three|3.00|1;4|four|4.00|1");
    });

    /// <summary>Tables without a common column are named as such when they are chosen.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task DifferentTablesAreNamed() => Interface.RunAsync(static async view =>
    {
        var shell = view.Shell;
        var (source, target) = (SourceFactory.CreateMemory(1), SourceFactory.CreateMemory(TargetNumber));
        _ = await source.ExecuteAsync("CREATE TABLE stock (id INTEGER PRIMARY KEY)", CancellationToken.None);
        _ = await target.ExecuteAsync("CREATE TABLE towns (city VARCHAR)", CancellationToken.None);
        await shell.Sources.AddAsync(source, null);
        await shell.Sources.AddAsync(target, null);
        var command = shell.Commands.RunAsync(Compare, new(shell, source, new(CatalogKind.Table, Stock), null));
        await Interface.UntilAsync(() => FormKeys.Shows(view, "The two sides have no column with the same name."));
        Interface.Click(shell.Dialogs, Cancel);
        await command;
    });

    /// <summary>The same table on both sides is refused, and changed settings start with the chosen key and columns.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task SettingsAreKept() => Interface.RunAsync(static async view =>
    {
        var shell = view.Shell;
        var source = SourceFactory.CreateMemory(1);
        _ = await source.ExecuteAsync($"{Left}; CREATE TABLE store AS SELECT * FROM stock", CancellationToken.None);
        await shell.Sources.AddAsync(source, null);
        var command = shell.Commands.RunAsync(Compare, new(shell, source, new(CatalogKind.Table, Stock), null));
        await Interface.UntilAsync(() => FormKeys.Shows(view, Ready) && HasColumns(view));
        Interface.Click(shell.Dialogs, CompareButton);
        await Interface.UntilAsync(() => FormKeys.Shows(view, "Both sides are the same."));
        FormKeys.Choose(view, "Right table or view", "main.store");
        await Interface.UntilAsync(() => KeyOf(view).Selected.Count == 1);
        for (var index = 0; index < KeyColumns; index++)
        {
            var list = Interface.Find<ListBox>(KeyOf(view));
            list.SelectedIndex = index;
            _ = list.ContainerFromIndex(index)!.Focus();
            Interface.Press(view, PhysicalKey.Space);
        }

        await Assert.That(string.Join(',', KeyOf(view).Selected)).IsEqualTo("name");
        Interface.Click(shell.Dialogs, CompareButton);
        await command;
        var page = shell.Pages.Current!;
        await ShowsAsync(page, "Only left: 0, Only right: 0, Changed: 0");
        Interface.Click(page.View, "Settings…");
        await Interface.UntilAsync(() => shell.Dialogs.IsOpen && HasColumns(view));
        await Assert.That(string.Join(',', KeyOf(view).Selected)).IsEqualTo("name");
    });

    /// <summary>Compares a table with a file that is not open yet, and writes a script that repairs the table.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task FileIsComparedAndScriptIsWritten() => Interface.RunWithFilesAsync(static async (view, directory) =>
    {
        var path = Path.Combine(directory.Path, "delivery.csv");
        await File.WriteAllTextAsync(path, "id,name,price\n1,one,1.00\n2,deux,2.00\n3,three,3.00\n");
        var shell = view.Shell;
        var source = SourceFactory.CreateMemory(1);
        _ = await source.ExecuteAsync(Left, CancellationToken.None);
        await shell.Sources.AddAsync(source, null);
        var command = shell.Commands.RunAsync(Compare, new(shell, source, new(CatalogKind.Table, Stock), null));
        await Interface.UntilAsync(() => FormKeys.Shows(view, Ready));
        FormKeys.Choose(view, "Right source", "Another file");
        FormKeys.Enter(view, "Right file", path);
        await Interface.UntilAsync(() => FormKeys.Shows(view, "delivery"));
        await Interface.UntilAsync(() => HasColumns(view));
        Interface.Click(shell.Dialogs, CompareButton);
        await command;
        await Assert.That(shell.Sources.Items.Count).IsEqualTo(TargetNumber);
        var page = shell.Pages.Current!;
        await ShowsAsync(page, "Only left: 0, Only right: 0, Changed: 1");
        Interface.Click(page.View, Equalize);
        await Interface.UntilAsync(() => FormKeys.Shows(view, "Left: stock in memory 1"));
        FormKeys.Choose(view, "How", "Write a script");
        Interface.Click(shell.Dialogs, Next);
        await Interface.UntilAsync(() => shell.Pages.Current != page);
        await Assert.That(((QueryPage)shell.Pages.Current!).Sql).Contains("UPDATE");
        await Assert.That(await SessionReader.TextAsync(source, "SELECT name FROM stock WHERE id = 2")).IsEqualTo("two");
    });

    /// <summary>
    /// While rows are read, no button gives its place to another one, so that a click on Cancel at the end of the comparison does not start it again.
    /// The keyboard goes to the rows when the button that had it cannot be used any more.
    /// </summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task LateCancelDoesNotStartAgain() => Interface.RunAsync(static async view =>
    {
        const string differences = "Only left: 0, Only right: 0, Changed: 30,000";
        var shell = view.Shell;
        var source = new HeldSession(SourceFactory.CreateMemory(1));
        _ = await source.ExecuteAsync(ManyRows, CancellationToken.None);
        await shell.Sources.AddAsync(source, null);
        await DataCompare.Open(shell, new(source, new(CatalogKind.Table, Stock)), new(source, new(CatalogKind.Table, "store")));
        var page = shell.Pages.Current!;
        await ShowsAsync(page, differences);
        var grid = Interface.Find<ResultGrid>(page.View);
        var again = Interface.Find<Button>(page.View, static button => Interface.NameOf(button) == Again);
        var cancel = Interface.Find<Button>(page.View, static button => Interface.NameOf(button) == Cancel);
        var places = (again.Bounds, cancel.Bounds);
        var reading = source.Hold(nameof(source.ExecuteAsync));
        _ = again.Focus();
        Interface.Press(view, PhysicalKey.Enter);
        await Interface.UntilAsync(() => reading.IsReached && cancel.IsEffectivelyEnabled);
        Interface.Draw();
        await Assert.That((again.Bounds, cancel.Bounds)).IsEqualTo(places);
        await Assert.That(grid.IsFocused).IsTrue();
        await Assert.That(cancel.Focus()).IsTrue();
        reading.Open();
        await ShowsAsync(page, differences);
        await Assert.That(grid.IsFocused).IsTrue();
        var rows = grid.Source;
        Interface.Click(cancel);
        await Assert.That(ReferenceEquals(grid.Source, rows)).IsTrue();
        await Assert.That(again.IsEffectivelyEnabled).IsTrue();
    });

    /// <summary>
    /// After another choice of the kinds, or another comparison, no difference is selected, because another one can have the place of the chosen one.
    /// Only all differences can be made equal then, until the user selects some again.
    /// </summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task OtherDifferencesAreNotSelected() => Interface.RunAsync(static async view =>
    {
        const string offer = "Only the 1 row selected";
        var shell = view.Shell;
        var (source, target) = (SourceFactory.CreateMemory(1), SourceFactory.CreateMemory(TargetNumber));
        _ = await source.ExecuteAsync(Left, CancellationToken.None);
        _ = await target.ExecuteAsync(Right, CancellationToken.None);
        await shell.Sources.AddAsync(source, null);
        await shell.Sources.AddAsync(target, null);
        await DataCompare.Open(shell, new(source, new(CatalogKind.Table, Stock)), new(target, new(CatalogKind.Table, Stock)));
        var page = shell.Pages.Current!;
        await ShowsAsync(page, Differences);
        var grid = Interface.Find<ResultGrid>(page.View);
        await Assert.That(grid.Current).IsEqualTo((0, 0));
        grid.Select(1, 0);
        await Assert.That(await OffersAsync()).IsTrue();

        var filter = Interface.Find<ToggleButton>(page.View, static button => button.Content is string text && text.StartsWith("Only left", StringComparison.Ordinal));
        Interface.Click(filter);
        await Assert.That(grid.Source!.Count).IsEqualTo(1 + 1);
        await Assert.That(grid.Current).IsNull();
        await Assert.That(await OffersAsync()).IsFalse();
        _ = grid.Focus();
        Interface.Press(view, PhysicalKey.ArrowDown);
        await Assert.That(grid.Current!.Value.Row).IsEqualTo(1);
        await Assert.That(await OffersAsync()).IsTrue();

        Interface.Click(page.View, Again);
        await ShowsAsync(page, Differences);
        await Assert.That(grid.Current).IsNull();

        async Task<bool> OffersAsync()
        {
            Interface.Click(page.View, Equalize);
            await Interface.UntilAsync(() => FormKeys.Shows(view, Side));
            var scope = Interface.Find<ComboBox>(shell.Dialogs, static box => Avalonia.Automation.AutomationProperties.GetName(box) == "Differences");
            var offers = scope.ItemCount == 1 + 1 && scope.Items[1]?.ToString() == offer;
            Interface.Press(view, PhysicalKey.Escape);
            await Interface.UntilAsync(() => !shell.Dialogs.IsOpen);
            return offers;
        }
    });

    /// <summary>A closed comparison releases its differences.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ClosedPagesAreReleased() => Interface.RunAsync(static async view =>
    {
        const int comparisons = 4;
        var shell = view.Shell;
        var source = SourceFactory.CreateMemory(1);
        _ = await source.ExecuteAsync(ManyRows, CancellationToken.None);
        await shell.Sources.AddAsync(source, null);
        var closed = new List<WeakReference>();
        for (var index = 0; index < comparisons; index++)
        {
            await DataCompare.Open(shell, new(source, new(CatalogKind.Table, Stock)), new(source, new(CatalogKind.Table, "store")));
            var page = shell.Pages.Current!;
            await ShowsAsync(page, "Only left: 0, Only right: 0, Changed: 30,000");
            await shell.Pages.CloseAsync(page);
            Interface.Resize(view, Sizes[0].Width, Sizes[0].Height + index);
            closed.Add(new(page));
        }

        // The window can keep the last page until it shows another one. The others are gone after a complete collection, once their work has ended.
        await Interface.UntilAsync(() => GC.GetTotalMemory(true) > 0 && closed.FindAll(static page => page.IsAlive).Count <= 1);
    });

    /// <summary>Finds the choice of the key.</summary>
    /// <param name="view">Main view.</param>
    /// <returns>List of the columns.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static ColumnPicker KeyOf(MainView view) => Interface.Find<ColumnPicker>(view.Shell.Dialogs);

    /// <summary>Tells whether the key and the compared columns were read. Each list arrives on its own, and moves the buttons below it.</summary>
    /// <param name="view">Main view.</param>
    /// <returns>Whether both lists have a selected column.</returns>
    private static bool HasColumns(MainView view)
    {
        var complete = 0;
        foreach (var visual in Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(view.Shell.Dialogs))
        {
            complete += visual is ColumnPicker { IsEffectivelyVisible: true, Selected.Count: > 0 } ? 1 : 0;
        }

        return complete == ColumnLists && FormKeys.Shows(view, PriceType);
    }

    /// <summary>Changes the second table with the shown differences.</summary>
    /// <param name="view">Main view.</param>
    /// <param name="page">Comparison.</param>
    /// <returns>Completion of the change.</returns>
    private static async Task EqualizeAsync(MainView view, IPage page)
    {
        Interface.Click(page.View, Equalize);
        await Interface.UntilAsync(() => FormKeys.Shows(view, Side));
        await CheckLayoutAsync(view, view.Shell.Dialogs);
        Interface.Click(view.Shell.Dialogs, Next);
        await Interface.UntilAsync(() => FormKeys.Shows(view, "This adds 1 row, changes 1 row. Either"));
        Interface.Click(view.Shell.Dialogs, "Change");
    }

    /// <summary>Checks the layout at every size.</summary>
    /// <param name="view">Main view.</param>
    /// <param name="part">Checked part.</param>
    /// <returns>Completion of the check.</returns>
    private static async Task CheckLayoutAsync(MainView view, Control part)
    {
        foreach (var (width, height) in Sizes)
        {
            Interface.Resize(view, width, height);
            await Assert.That(LayoutCheck.Problems(part)).IsEmpty();
        }
    }

    /// <summary>Waits for the end of a comparison. Its numbers are already displayed while it still reads, but its buttons do not work before the end.</summary>
    /// <param name="page">Comparison.</param>
    /// <param name="filters">Expected texts of the filters.</param>
    /// <returns>Completion when the comparison can be used.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static Task ShowsAsync(IPage page, string filters) =>
        Interface.UntilAsync(() => Text(page) == filters && Interface.Find<Button>(page.View, static button => Interface.NameOf(button) == Again).IsEffectivelyEnabled);

    /// <summary>Reads the filters.</summary>
    /// <param name="page">Comparison.</param>
    /// <returns>Their texts.</returns>
    private static string Text(IPage page)
    {
        var texts = new List<string>();
        foreach (var visual in Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(page.View))
        {
            if (visual is ToggleButton { Content: string text })
            {
                texts.Add(text);
            }
        }

        return string.Join(", ", texts);
    }
}
