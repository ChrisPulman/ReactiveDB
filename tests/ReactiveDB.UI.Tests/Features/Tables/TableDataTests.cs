// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Features.Sources;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;
using ReactiveDB.UI.Tests.Data.Editing;
using ReactiveDB.UI.Tests.Views;
using ReactiveDB.UI.Views;
using ReactiveDB.UI.Views.Tables;

namespace ReactiveDB.UI.Tests.Features.Tables;

/// <summary>Checks how the rows of a table are found, ordered and arranged.</summary>
public sealed class TableDataTests
{
    /// <summary>Column of the names.</summary>
    private const string Name = "name";

    /// <summary>Column with yes or no values.</summary>
    private const string Member = "member";

    /// <summary>Name of the table.</summary>
    private const string Table = "people";

    /// <summary>Names in the order of the key.</summary>
    private const string Everybody = "Ada Bob Cleo Dan";

    /// <summary>People who live in Paris.</summary>
    private const string Parisians = "Bob Cleo";

    /// <summary>Condition of the rows.</summary>
    private const string Condition = "id is 3";

    /// <summary>Button that opens the list of columns.</summary>
    private const string ColumnsButton = "Columns…";

    /// <summary>Third row or column.</summary>
    private const int Third = 2;

    /// <summary>Fourth row or column.</summary>
    private const int Fourth = 3;

    /// <summary>Fifth column.</summary>
    private const int Fifth = 4;

    /// <summary>Width that a user chose.</summary>
    private const int ChosenWidth = 150;

    /// <summary>Columns of the wide table whose name contains the search text.</summary>
    private const int Matching = 11;

    /// <summary>Tables with a few rows.</summary>
    private const string People = """
        CREATE TABLE people (id INTEGER PRIMARY KEY, name VARCHAR, city VARCHAR, born DATE, member BOOLEAN);
        INSERT INTO people VALUES (1, 'Ada', 'London', DATE '1815-12-10', TRUE), (2, 'Bob', 'Paris', NULL, FALSE),
            (3, 'Cleo', 'Paris', DATE '1990-01-02', TRUE), (4, 'Dan', NULL, DATE '1990-01-03', NULL);
        """;

    /// <summary>Longest creation of the sample on a busy machine.</summary>
    private static readonly TimeSpan SampleTime = TimeSpan.FromSeconds(15);

    /// <summary>A date is chosen with the keyboard in a calendar whose weeks fill its width.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ChoosesDates() => TablePage.RunAsync(People, Table, static async page =>
    {
        const string born = "born";
        page.Select(Third, born);
        page.Press(PhysicalKey.F2);
        page.Press(PhysicalKey.F4);
        var calendar = Interface.Find<Calendar>(TopLevel.GetTopLevel(page.View)!);
        var day = Interface.Find<CalendarDayButton>(calendar);
        await Assert.That((day.Bounds.Width + day.Margin.Left + day.Margin.Right) * Enum.GetValues<DayOfWeek>().Length).IsBetween(calendar.Bounds.Width - 1, calendar.Bounds.Width + 1);
        await Assert.That(Interface.Find<Border>(calendar, static border => border.Name == "BackgroundLayer").Background).IsEqualTo(Avalonia.Media.Brushes.Transparent);
        page.Press(PhysicalKey.ArrowRight);
        page.Press(PhysicalKey.Enter);
        page.Press(PhysicalKey.Enter);
        await Assert.That(page.Text(Third, born)).IsEqualTo("1990-01-03");
    });

    /// <summary>A double-click opens the rows, a click on a name orders them, and Shift adds a further key.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task OpensAndSorts() => TablePage.RunAsync(People, Table, static async page =>
    {
        await page.Shell.OpenAsync(page.Section.Session, page.Section.Item);
        await Assert.That(page.Shell.Pages.Current).IsTypeOf<SectionPage>();
        await Assert.That(Interface.Focused(page.View)).IsSameReferenceAs(page.Grid);
        await Assert.That(page.Layout.Status.Text).IsEqualTo("4 rows");
        await Assert.That(page.Texts(Name)).IsEqualTo(Everybody);
        page.ClickHeader(Name);
        page.ClickHeader(Name);
        await page.SettleAsync();
        await Assert.That(page.Texts(Name)).IsEqualTo("Dan Cleo Bob Ada");
        await Assert.That(page.Grid.Sorts.Count).IsEqualTo(1);
        page.ClickHeader("city");
        page.ClickHeader(Name, RawInputModifiers.Shift);
        page.ClickHeader(Name, RawInputModifiers.Shift);
        await page.SettleAsync();
        await Assert.That(page.Texts(Name)).IsEqualTo("Ada Cleo Bob Dan");
        await Assert.That(page.Section.Sql()).Contains("ORDER BY");
        page.ClickHeader(Name);
        page.ClickHeader(Name);
        page.ClickHeader(Name);
        await Assert.That(page.Grid.Sorts.Count).IsEqualTo(0);
        await Assert.That(page.Problems()).IsEmpty();
    });

    /// <summary>Conditions are added, changed and removed with the keyboard, and a wrong value is explained.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task FiltersWithTheKeyboard() => TablePage.RunAsync(People, Table, static async page =>
    {
        page.Select(0, "id");
        page.Press(PhysicalKey.L, RawInputModifiers.Control);
        await Assert.That(page.Problems()).IsEmpty();
        page.Type("many");
        page.Press(PhysicalKey.Enter);
        await Assert.That(page.Section.Arrangement.Filters.Count).IsEqualTo(0);
        page.Press(PhysicalKey.A, RawInputModifiers.Control);
        page.Type("3");
        await Assert.That((Interface.Focused(page.View) as TextBox)?.Text).IsEqualTo("3");
        page.Press(PhysicalKey.Enter);
        await page.SettleAsync();
        await Assert.That(page.Chips()).IsEqualTo(Condition);
        await Assert.That(page.Texts(Name)).IsEqualTo("Cleo");
        await Assert.That(page.Layout.Status.Text).IsEqualTo("1 row found");
        await Assert.That(Interface.Focused(page.View)).IsSameReferenceAs(page.Grid);
        await Assert.That(page.Problems()).IsEmpty();
        page.Click("Remove the condition id is 3");
        await page.SettleAsync();
        await Assert.That(page.Texts(Name)).IsEqualTo(Everybody);
        await Assert.That(Interface.Find<FilterBar>(page.View, static bar => !bar.IsVisible)).IsNotNull();
    });

    /// <summary>Escape in a condition returns to the condition that was changed, and to the rows from a new one.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task EscapeReturnsToTheCondition() => TablePage.RunAsync(People, Table, static async page =>
    {
        page.Select(0, "id");
        page.Press(PhysicalKey.L, RawInputModifiers.Control);
        page.Press(PhysicalKey.Escape);
        await Assert.That(Interface.Focused(page.View)).IsSameReferenceAs(page.Grid);
        page.Press(PhysicalKey.L, RawInputModifiers.Control);
        page.Type("3");
        page.Press(PhysicalKey.Enter);
        await page.SettleAsync();
        page.Click(Condition);
        await Interface.UntilAsync(() => Interface.Focused(page.View) is TextBox);
        page.Press(PhysicalKey.Escape);
        await Assert.That(Avalonia.Automation.AutomationProperties.GetName(Interface.Focused(page.View)!)).IsEqualTo(Condition);
        await Assert.That(page.Chips()).IsEqualTo(Condition);
    });

    /// <summary>A click on the column of a condition lists every column, typed text narrows the list, and Enter takes the chosen one.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ChoosesTheColumnOfACondition() => TablePage.RunAsync(People, Table, static async page =>
    {
        page.Select(0, "id");
        page.Press(PhysicalKey.L, RawInputModifiers.Control);
        var box = Interface.Find<AutoCompleteBox>(page.View);
        Interface.Click(Interface.Find<TextBox>(box));
        await Interface.UntilAsync(() => box.IsDropDownOpen && Listed(box) == Fifth + 1);
        page.Type("mem");
        await Interface.UntilAsync(() => Listed(box) == 1);
        page.Press(PhysicalKey.ArrowDown);
        page.Press(PhysicalKey.Enter);
        await Interface.UntilAsync(() => !box.IsDropDownOpen);
        await Assert.That(box.Text).IsEqualTo(Member);
        await Assert.That(page.Problems()).IsEmpty();
        page.Repeat(PhysicalKey.Tab, 1 + 1);
        page.Press(PhysicalKey.ArrowDown);
        page.Press(PhysicalKey.Enter);
        await page.SettleAsync();
        await Assert.That(page.Chips()).IsEqualTo("member is true");

        static int Listed(AutoCompleteBox box) => Interface.Find<ListBox>((Avalonia.Visual)Interface.Find<Popup>(box).Child!).ItemCount;
    });

    /// <summary>A part of a column name is enough: Enter and Tab complete it to the first column that is listed for it.</summary>
    /// <param name="key">Key after the text.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(PhysicalKey.Enter)]
    [Arguments(PhysicalKey.Tab)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task CompletesTheColumnOfACondition(PhysicalKey key) => TablePage.RunAsync(People, Table, async page =>
    {
        page.Select(0, "id");
        page.Press(PhysicalKey.L, RawInputModifiers.Control);
        var box = Interface.Find<AutoCompleteBox>(page.View);
        Interface.Click(Interface.Find<TextBox>(box));
        page.Type("emb");
        await Interface.UntilAsync(() => box.IsDropDownOpen);
        page.Press(key);
        await Interface.UntilAsync(() => !box.IsDropDownOpen);
        await Assert.That(box.Text).IsEqualTo(Member);
        await Assert.That(page.Problems()).IsEmpty();
        await Assert.That(box.IsKeyboardFocusWithin).IsEqualTo(key is PhysicalKey.Enter);
    });

    /// <summary>The cell menu filters by the current value, also when it is missing, and every condition can be removed at once.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task FiltersByValue() => TablePage.RunAsync(People, Table, static async page =>
    {
        page.Select(1, "city");
        page.Section.FilterByValue(FilterOperator.Equal);
        await page.SettleAsync();
        await Assert.That(page.Texts(Name)).IsEqualTo(Parisians);
        page.Select(1, Member);
        page.Section.FilterByValue(FilterOperator.NotEqual);
        await page.SettleAsync();
        await Assert.That(page.Texts(Name)).IsEqualTo("Bob");
        page.Click("Clear all");
        await page.SettleAsync();
        page.Select(Fourth, "city");
        page.Section.FilterByValue(FilterOperator.Equal);
        await page.SettleAsync();
        await Assert.That(page.Texts(Name)).IsEqualTo("Dan");
        await Assert.That(page.Chips()).IsEqualTo("city is empty");
        page.Section.ShowAll();
        await page.SettleAsync();
        await Assert.That(page.Texts(Name)).IsEqualTo(Everybody);
    });

    /// <summary>A text without characters looks empty, so the condition finds it like a missing value.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task FindsEmptyTexts() => TablePage.RunAsync($"{People} UPDATE people SET city = '' WHERE id = 1;", Table, static async page =>
    {
        page.Select(Fourth, "city");
        page.Section.FilterByValue(FilterOperator.Equal);
        await page.SettleAsync();
        await Assert.That(page.Texts(Name)).IsEqualTo("Ada Dan");
        page.Section.ShowAll();
        await page.SettleAsync();
        page.Select(Fourth, "city");
        page.Section.FilterByValue(FilterOperator.NotEqual);
        await page.SettleAsync();
        await Assert.That(page.Texts(Name)).IsEqualTo(Parisians);
    });

    /// <summary>The search looks into every column, and Escape shows all rows again.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task FindsInAllColumns() => TablePage.RunAsync(People, Table, static async page =>
    {
        page.Press(PhysicalKey.F, RawInputModifiers.Control | RawInputModifiers.Shift);
        await Assert.That(Interface.Focused(page.View)).IsSameReferenceAs(page.Layout.Find);
        page.Type("paris");
        await Interface.UntilAsync(() => page.Section.Arrangement.Find.Length != 0);
        await page.SettleAsync();
        await Assert.That(page.Texts(Name)).IsEqualTo(Parisians);
        page.Press(PhysicalKey.A, RawInputModifiers.Control);
        page.Type("nobody");
        page.Press(PhysicalKey.Enter);
        await page.SettleAsync();
        await Assert.That(page.Layout.Note).IsEqualTo("No row meets the conditions.");
        await Assert.That(IsReady(page)).IsFalse();
        await Assert.That(page.Problems()).IsEmpty();
        page.Press(PhysicalKey.Escape);
        await page.SettleAsync();
        await Assert.That(page.Texts(Name)).IsEqualTo(Everybody);
        await Assert.That(Interface.Focused(page.View)).IsSameReferenceAs(page.Grid);
        await Interface.UntilAsync(() => IsReady(page));

        static bool IsReady(TablePage page) => Interface.Find<Button>(page.View, static button => Interface.NameOf(button) == "Delete").IsEnabled;
    });

    /// <summary>A change of the database is announced, a refresh keeps the position, and rows can be refreshed automatically.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task AnnouncesChanges() => TablePage.RunAsync(People, Table, static async page =>
    {
        page.Select(Third, "city");
        _ = await page.Section.Session.ExecuteAsync("INSERT INTO people VALUES (5, 'Eve', 'Rome', NULL, NULL)", CancellationToken.None);
        await Interface.UntilAsync(() => page.Layout.Notice.IsVisible);
        await Assert.That(page.Layout.Notice.Text).IsEqualTo("The database changed since these rows were read.");
        await Assert.That(page.Problems()).IsEmpty();
        await Assert.That(page.Texts(Name)).IsEqualTo(Everybody);
        page.Press(PhysicalKey.F5);
        await Interface.UntilAsync(() => page.Rows.Rows.Count == 1 + 1 + 1 + 1 + 1);
        await Assert.That(page.Layout.Notice.IsVisible).IsFalse();
        await Assert.That(page.Grid.Current).IsEqualTo((Third, Third));
        page.Section.RefreshAutomatically(true);
        _ = await page.Section.Session.ExecuteAsync("DELETE FROM people WHERE id > 2", CancellationToken.None);
        await Interface.UntilAsync(() => page.Rows.Rows.Count == 1 + 1);
        await Assert.That(page.Texts(Name)).IsEqualTo("Ada Bob");
        await Assert.That(page.Layout.Notice.IsVisible).IsFalse();
    });

    /// <summary>A table whose structure changed is opened again, and one that was dropped is explained.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task FollowsStructure() => TablePage.RunAsync(People, Table, static async page =>
    {
        _ = await page.Section.Session.ExecuteAsync("ALTER TABLE people ADD COLUMN phone VARCHAR", CancellationToken.None);
        await Interface.UntilAsync(() => page.Layout.Notice.IsVisible);
        page.Press(PhysicalKey.F5);
        await Interface.UntilAsync(() => page.Rows.IndexOf("phone") > 0);
        await page.SettleAsync();
        await Assert.That(page.Texts(Name)).IsEqualTo(Everybody);
        await Assert.That(page.Layout.Notice.IsVisible).IsFalse();
        _ = await page.Section.Session.ExecuteAsync("DROP TABLE people", CancellationToken.None);
        page.Press(PhysicalKey.F5);
        await Interface.UntilAsync(() => page.Shell.Work.Latest.Value.IsError);
        await Assert.That(page.Message).Contains(Table);
    });

    /// <summary>Columns can be found, hidden, ordered and frozen, and the arrangement returns when the table is opened again.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RemembersArrangement() => TablePage.RunAsync(People, Table, static async page =>
    {
        page.Click(ColumnsButton);
        var dialog = await page.DialogAsync();
        await Assert.That(string.Join('\n', LayoutCheck.Problems(dialog))).IsEmpty();
        page.Type("memb");
        page.Press(PhysicalKey.ArrowDown);
        page.Press(PhysicalKey.Space);
        page.Press(PhysicalKey.Enter);
        await page.ClosedAsync();
        await Assert.That(page.Layout.Status.Text).IsEqualTo("4 rows, 1 column hidden");
        page.Click(ColumnsButton);
        _ = await page.DialogAsync();
        page.Type("born");
        page.Press(PhysicalKey.ArrowDown);
        Interface.Find<TextBox>(page.View, static box => box.PlaceholderText == "Find a column").Text = string.Empty;
        page.Click("First");
        page.Click("Freeze");
        page.Click("Apply");
        await page.ClosedAsync();
        await Assert.That(string.Join(' ', page.Grid.Columns.Order)).IsEqualTo("3 0 1 2 4");
        await Assert.That(page.Grid.Columns.Frozen).IsEqualTo(1);
        page.Grid.Columns.Resize(1, ChosenWidth);
        page.Grid.Columns.StateOf(0).Measured = int.MaxValue;
        page.ClickHeader(Name);
        await page.SettleAsync();
        var (session, item) = (page.Section.Session, page.Section.Item);
        await Assert.That(await page.Shell.Pages.CloseAsync(page.Shell.Pages.Current!)).IsTrue();
        var again = await TablePage.OpenAsync(page.View, session, item);
        await Assert.That(string.Join(' ', again.Grid.Columns.Order)).IsEqualTo("3 0 1 2 4");
        await Assert.That(again.Grid.Columns.Count).IsEqualTo(1 + 1 + 1 + 1);
        await Assert.That(again.Grid.Columns.Frozen).IsEqualTo(1);
        await Assert.That(again.Grid.Columns.Width(1)).IsEqualTo(ChosenWidth);
        await Assert.That(again.Grid.Sorts[0]).IsEqualTo(new(1, false));
    });

    /// <summary>Other features receive exactly what is shown, and the query opens in an editor.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task OffersWhatIsShown() => TablePage.RunAsync(People, Table, static async page =>
    {
        page.Select(1, "city");
        page.Section.FilterByValue(FilterOperator.Equal);
        page.Section.Sort(0, true, false);
        page.Grid.ArrangeColumns([1, 0, Third, Fourth, Fifth], new HashSet<int> { Third, Fourth, Fifth }, -1);
        await page.SettleAsync();
        var offer = page.Shell.Target.Offer!;
        await Assert.That(offer.Relation).IsEqualTo(page.Section.Item);
        var result = await page.Section.Session.ExecuteAsync(offer.Sql, CancellationToken.None);
        var rows = new List<string>();
        await foreach (var row in result.Rows!.Rows)
        {
            rows.Add(string.Join(' ', row));
        }

        await Assert.That(string.Join(", ", rows)).IsEqualTo("Cleo 3, Bob 2");
        page.Section.ShowSql();
        await Assert.That(Interface.Find<QueryView>(page.View, static query => query.IsEffectivelyVisible).Sql).IsEqualTo(offer.Sql);
        await Assert.That(page.Shell.Pages.Current!.Title.Value.Text).IsEqualTo("Rows of people");
    });

    /// <summary>Views and tables of read-only databases show why they cannot be edited, and typing says it too.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ExplainsReadOnlyRows() => TablePage.RunAsync($"{People} CREATE VIEW members AS SELECT id, name FROM people WHERE member;", "members", static async page =>
    {
        await Assert.That(page.Texts(Name)).IsEqualTo("Ada Cleo");
        await Assert.That(page.Layout.Restriction.IsVisible).IsTrue();
        await Assert.That(page.Layout.Restriction.Text).IsEqualTo(page.Section.Rows?.Table.ReadOnlyReason);
        await Assert.That(page.Section.Editing).IsNull();
        await Assert.That(Interface.Find<Button>(page.View, static button => Interface.NameOf(button) == "Add row").IsEnabled).IsFalse();
        page.Select(0, Name);
        page.Press(PhysicalKey.Enter);
        var dialog = await page.DialogAsync();
        await Assert.That(Interface.Find<TextBox>(dialog).Text).IsEqualTo("Ada");
        page.Press(PhysicalKey.Escape);
        await page.ClosedAsync();
        await Assert.That(page.Problems()).IsEmpty();
    });

    /// <summary>A table with a thousand columns opens, and its columns can be chosen.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task HandlesManyColumns()
    {
        const int columns = 1000;
        var names = TestRows.Generate(columns, ", ", static index => $"c{index + 1} INTEGER");
        var values = string.Join(", ", Enumerable.Range(1, columns));
        await TablePage.RunAsync($"CREATE TABLE wide ({names}, PRIMARY KEY (c1)); INSERT INTO wide VALUES ({values});", "wide", static async page =>
        {
            await Assert.That(page.Grid.Columns.Count).IsEqualTo(columns);
            page.Press(PhysicalKey.End);
            page.Press(PhysicalKey.Enter, RawInputModifiers.Alt);
            await Assert.That((Interface.Focused(page.View) as TextBox)?.Text).IsEqualTo("1000");
            await Assert.That(page.Problems()).IsEmpty();
            page.Press(PhysicalKey.Enter, RawInputModifiers.Alt);
            await Assert.That(page.Section.ShowsForm).IsFalse();
            page.Click(ColumnsButton);
            var dialog = await page.DialogAsync();
            page.Click("Hide listed");
            _ = Interface.Find<TextBox>(dialog, static box => box.PlaceholderText == "Find a column").Focus();
            page.Type("c99x");
            await Assert.That(Interface.Find<TextBlock>(dialog, static text => text.Text == "No column name contains this text.").IsEffectivelyVisible).IsTrue();
            page.Press(PhysicalKey.Backspace);
            page.Click("Show listed");
            page.Click("Apply");
            await page.ClosedAsync();
            await Assert.That(page.Grid.Columns.Count).IsEqualTo(Matching);
            page.Press(PhysicalKey.Enter, RawInputModifiers.Alt);
            await Assert.That(page.Section.ShowsForm).IsTrue();
            await Assert.That(page.Problems()).IsEmpty();
        });
    }

    /// <summary>Every section of the sample has a layout without overlaps at each window size.</summary>
    /// <param name="width">Window width.</param>
    /// <param name="height">Window height.</param>
    /// <param name="theme">Theme.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(640, 420, "Light")]
    [Arguments(640, 420, "Dark")]
    [Arguments(1024, 700, "Light")]
    [Arguments(1024, 700, "Dark")]
    [Arguments(1280, 860, "Light")]
    [Arguments(1280, 860, "Dark")]
    [Arguments(1920, 1080, "Light")]
    [Arguments(1920, 1080, "Dark")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task EverythingFits(int width, int height, string theme) => Interface.RunAsync(settings => settings with { Theme = Enum.Parse<ThemeChoice>(theme) }, async (_, view) =>
    {
        Interface.Resize(view, width, height);
        using var limit = new CancellationTokenSource(SampleTime);
        var session = await SampleShop.CreateAsync(1, limit.Token);
        var page = await TablePage.OpenAsync(view, session, new(CatalogKind.Table, "customers", "main"));
        await CheckAsync("rows");
        page.Select(Fourth, "city");
        page.Section.FilterByValue(FilterOperator.Equal);
        page.Section.FilterByValue(FilterOperator.NotEqual);
        page.Section.AddFilter(Third);
        await page.SettleAsync();
        await CheckAsync("filters");
        page.Section.ShowAll();
        await page.SettleAsync();
        page.Section.AddRow();
        page.Type("many");
        page.Press(PhysicalKey.Tab);
        await Interface.UntilAsync(() => page.Edits.IsVisible);
        page.Select(page.Rows.Rows.Count - 1, "id");
        await CheckAsync("changes");
        page.Section.ToggleForm(true);
        await CheckAsync("form");
        await CheckDialogAsync(page.Shell.Commands.RunAsync("rows-columns"), "columns");
        await CheckDialogAsync(page.Shell.Commands.RunAsync("rows-open-value"), "value");
        page.Section.Rows!.Edits!.Clear();
        await Interface.UntilAsync(() => !page.Section.IsChanged);

        async Task CheckAsync(string name)
        {
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            await Assert.That(page.Problems()).IsEmpty().Because(name);
        }

        async Task CheckDialogAsync(Task closed, string name)
        {
            var dialog = await page.DialogAsync();
            await Assert.That(string.Join('\n', LayoutCheck.Problems(dialog))).IsEmpty().Because(name);
            Interface.Press(view, PhysicalKey.Escape);
            await closed;
        }
    });
}
