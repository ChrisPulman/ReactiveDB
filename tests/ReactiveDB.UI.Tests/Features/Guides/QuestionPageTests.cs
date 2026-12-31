// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.Input;
using ReactiveDB.UI.Data.Guides;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Features.Guides;
using ReactiveDB.UI.State;
using ReactiveDB.UI.State.Guides;
using ReactiveDB.UI.Tests.Data;
using ReactiveDB.UI.Tests.Views;
using ReactiveDB.UI.Views;
using ReactiveDB.UI.Views.Guides;

namespace ReactiveDB.UI.Tests.Features.Guides;

/// <summary>Builds questions with the mouse and the keyboard.</summary>
public sealed class QuestionPageTests
{
    /// <summary>Command that opens a question.</summary>
    private const string Ask = "ask-question";

    /// <summary>Primary button of the forms.</summary>
    private const string Add = "Add";

    /// <summary>Table with one row for each sold product.</summary>
    private const string Lines = "order_lines";

    /// <summary>Table with one row for each order.</summary>
    private const string Orders = "orders";

    /// <summary>Column with few different values.</summary>
    private const string Status = "status";

    /// <summary>Button that adds columns.</summary>
    private const string Columns = "Columns…";

    /// <summary>Button that adds a total.</summary>
    private const string Total = "Total…";

    /// <summary>Button that adds a condition.</summary>
    private const string Condition = "Condition…";

    /// <summary>Input of the column of a total.</summary>
    private const string Column = "Column";

    /// <summary>Input with the number of rows, and the total that counts them.</summary>
    private const string RowCount = "Number of rows";

    /// <summary>Input of the kind of value of a total.</summary>
    private const string Of = "Of";

    /// <summary>Kind of value that is calculated from two columns.</summary>
    private const string Calculated = "Two values calculated together";

    /// <summary>Two parts of the same kind.</summary>
    private const int Both = 2;

    /// <summary>Limit of an answer.</summary>
    private const int Rows = 20;

    /// <summary>A person without SQL knowledge finds the total sales per month and city of the sample shop.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task AnswersTotalSalesPerMonthAndCity() => Interface.RunAsync(static async view =>
    {
        var session = await GuidePages.OpenSampleAsync(view);
        var page = await OpenAsync(view);
        Interface.Type(view, Lines);
        Interface.Press(view, PhysicalKey.Enter);
        Interface.Click(view, "Add orders");
        Interface.Click(view, "Add stores");
        Interface.Click(view, Columns);
        GuidePages.Check(view, "month of orders.placed", "stores.city");
        await GuidePages.AcceptAsync(view, Add);
        Interface.Click(view, Total);
        await GuidePages.ChooseAsync(view, Of, Calculated);
        await GuidePages.ChooseAsync(view, Column, "order_lines.quantity");
        await GuidePages.ChooseAsync(view, "Second value", "order_lines.price");
        GuidePages.Enter(view, "Name in the answer", "Total sales");
        await GuidePages.AcceptAsync(view, Add);

        var answer = await GuidePages.ReadAsync(page.Answer);
        const string sql =
            """
            SELECT date_trunc('month', o.placed) AS period, s.city AS city, sum(l.quantity * l.price) AS total
            FROM order_lines AS l JOIN orders AS o ON o.id = l.order_id JOIN stores AS s ON s.id = o.store_id
            GROUP BY 1, 2 ORDER BY 1, 2 LIMIT 100
            """;
        await Assert.That(answer).IsEqualTo(await SessionReader.TextAsync(session, sql));
        await Assert.That(page.Title.Value.IsChanged).IsTrue();
    });

    /// <summary>Columns that are added after a total are shown before it, as groups are read.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task GroupsComeBeforeTotals() => Interface.RunAsync(static async view =>
    {
        _ = await GuidePages.OpenSampleAsync(view);
        var page = await OpenAsync(view);
        Interface.Type(view, "stores");
        Interface.Press(view, PhysicalKey.Enter);
        Interface.Click(view, Total);
        await GuidePages.AcceptAsync(view, Add);
        Interface.Click(view, Columns);
        GuidePages.Check(view, "city");
        await GuidePages.AcceptAsync(view, Add);
        _ = await GuidePages.ReadAsync(page.Answer);
        await Assert.That(string.Join(' ', page.Answer.Results.Selected!.Rows!.Columns.Current)).StartsWith("city ");
    });

    /// <summary>A sum over a table whose rows repeat in a join warns, and a sum over the table with the most rows does not.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task WarnsAboutRepeatedRows() => Interface.RunAsync(static async view =>
    {
        const string warning = "can be wrong";
        _ = await GuidePages.OpenSampleAsync(view);
        var page = await OpenAsync(view);
        Interface.Type(view, Lines);
        Interface.Press(view, PhysicalKey.Enter);
        Interface.Click(view, "Add products");
        Interface.Click(view, Total);
        await GuidePages.ChooseAsync(view, Column, "products.price");
        await GuidePages.AcceptAsync(view, Add);
        _ = await GuidePages.ReadAsync(page.Answer);
        await Assert.That(GuidePages.Texts(page.Answer)).Contains($"The sum of price {warning}");

        Interface.Press(view, PhysicalKey.Z, RawInputModifiers.Control);
        Interface.Click(view, Total);
        await GuidePages.ChooseAsync(view, Of, Calculated);
        await GuidePages.ChooseAsync(view, Column, "order_lines.quantity");
        await GuidePages.ChooseAsync(view, "Second value", "products.price");
        await GuidePages.AcceptAsync(view, Add);
        _ = await GuidePages.ReadAsync(page.Answer);
        await Assert.That(GuidePages.Texts(page.Answer)).DoesNotContain(warning);
    });

    /// <summary>Conditions, sorting and the number of rows are chosen with the keyboard, and steps are undone and repeated.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task FiltersSortsAndUndoes() => Interface.RunAsync(static async view =>
    {
        var session = await GuidePages.OpenSampleAsync(view);
        var page = await OpenAsync(view);
        Interface.Type(view, "customers");
        Interface.Press(view, PhysicalKey.Enter);
        await Assert.That(Interface.NameOf((Button)Interface.Focused(view)!)).IsEqualTo(Columns);
        Interface.Click(view, Condition);
        await GuidePages.ChooseAsync(view, "Value", "country");
        GuidePages.Enter(view, "Text", "Norway");
        await GuidePages.AcceptAsync(view, Add);
        await Assert.That(Interface.NameOf((Button)Interface.Focused(view)!)).IsEqualTo(Condition);
        Interface.Click(view, Condition);
        await GuidePages.ChooseAsync(view, "Value", "id");
        await GuidePages.ChooseAsync(view, "Comparison", "is at most");
        GuidePages.Enter(view, "Number", "30");
        await GuidePages.AcceptAsync(view, Add);
        Interface.Click(view, "Sorting…");
        await GuidePages.ChooseAsync(view, "Sort by", "id");
        await GuidePages.AcceptAsync(view, Add);
        const string sorted = "SELECT * FROM customers WHERE country = 'Norway' AND id <= 30 ORDER BY id DESC";
        await Assert.That(await GuidePages.ReadAsync(page.Answer)).IsEqualTo(await SessionReader.TextAsync(session, sorted));
        await GuidePages.ChooseAsync(view, RowCount, "First row");
        await Assert.That(await GuidePages.ReadAsync(page.Answer)).IsEqualTo(await SessionReader.TextAsync(session, $"{sorted} LIMIT 1"));
        await Assert.That(page.Question.Filters.Count).IsEqualTo(Both);
        while (page.Question.Filters.Count != 1)
        {
            Interface.Press(view, PhysicalKey.Z, RawInputModifiers.Control);
        }

        await Assert.That(await GuidePages.ReadAsync(page.Answer)).IsEqualTo(await SessionReader.TextAsync(session, "SELECT * FROM customers WHERE country = 'Norway'"));
        Interface.Press(view, PhysicalKey.Y, RawInputModifiers.Control);
        await Assert.That(page.Question.Filters.Count).IsEqualTo(Both);
        Interface.Press(view, PhysicalKey.Z, RawInputModifiers.Meta);
        await Assert.That(page.Question.Filters.Count).IsNotEqualTo(Both);
        Interface.Press(view, PhysicalKey.Z, RawInputModifiers.Meta | RawInputModifiers.Shift);
        await Assert.That(page.Question.Filters.Count).IsEqualTo(Both);
    });

    /// <summary>A condition keeps the values that no row has at the moment when the user adds another one.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ConditionKeepsItsValues() => Interface.RunAsync(static async view =>
    {
        const string absent = "delayed";
        _ = await GuidePages.OpenSampleAsync(view);
        var page = await OpenAsync(view);
        page.Change(new([]) { Tables = [new(Orders, Orders, "main")], Filters = [new(FilterOperator.OneOf, ["sent", absent]) { Column = new(Orders, Status) }] });

        // The page ignores the form until it has read the columns of the table.
        _ = await GuidePages.ReadAsync(page.Answer);
        page.EditFilter(0);
        var list = Interface.Find<ListBox>(view.Shell.Dialogs, static list => list.IsEffectivelyVisible);
        await Interface.UntilAsync(() => list.ItemCount > Both);
        GuidePages.Check(view, "open");
        await GuidePages.AcceptAsync(view, "Change");
        await Assert.That(string.Join(" ", page.Question.Filters[0].Values)).IsEqualTo($"open sent {absent}");
    });

    /// <summary>A saved question returns with every part, and closing asks only while something is not saved.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task SavesAndOpensAgain() => Interface.RunAsync(static async view =>
    {
        const string name = "Orders by status";
        _ = await GuidePages.OpenSampleAsync(view);
        var page = await OpenAsync(view);
        Interface.Type(view, Orders);
        Interface.Press(view, PhysicalKey.Enter);
        Interface.Click(view, Columns);
        GuidePages.Check(view, Status);
        await GuidePages.AcceptAsync(view, Add);
        Interface.Click(view, Total);
        await GuidePages.ChooseAsync(view, "Show", RowCount);
        await GuidePages.AcceptAsync(view, Add);
        var rows = await GuidePages.ReadAsync(page.Answer);
        var question = page.Question;
        var closing = view.Shell.Pages.CloseAsync(page);
        await Interface.UntilAsync(() => view.Shell.Dialogs.IsOpen);
        Interface.Press(view, PhysicalKey.Escape);
        await Assert.That(await closing).IsFalse();
        Interface.Press(view, PhysicalKey.S, RawInputModifiers.Control);
        Interface.Type(view, name);
        await GuidePages.AcceptAsync(view, "Save");
        await Assert.That(page.Title.Value).IsEqualTo(new(name, page.Session.Name));
        await Assert.That(await view.Shell.Pages.CloseAsync(page)).IsTrue();

        var opening = view.Shell.Commands.RunAsync("open-question");
        await GuidePages.AcceptAsync(view, "Open");
        await opening;
        var again = (QuestionPage)view.Shell.Pages.Current!;
        await Assert.That(again).IsNotEqualTo(page);
        await Assert.That(await GuidePages.ReadAsync(again.Answer)).IsEqualTo(rows);
        await Assert.That(again.Question).IsEqualTo(question);
        await Assert.That(again.Title.Value.IsChanged).IsFalse();

        await view.Shell.Commands.RunAsync(GuidePages.Tasks);
        Interface.Type(view, "orders by");
        Interface.Press(view, PhysicalKey.Tab);
        Interface.Press(view, PhysicalKey.Delete);
        await GuidePages.AcceptAsync(view, "Delete question");
        await Assert.That(GuidePages.Texts(view.Shell.Pages.Current!.View)).DoesNotContain(name);
    });

    /// <summary>A question becomes a view with the same rows, and its SQL continues in an editor.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task BecomesAViewAndAnEditor() => Interface.RunAsync(static async view =>
    {
        var session = await GuidePages.OpenSampleAsync(view);
        var page = await OpenAsync(view);
        Interface.Type(view, "stores");
        Interface.Press(view, PhysicalKey.Enter);
        Interface.Click(view, Columns);
        GuidePages.Check(view, "city", "country");
        await GuidePages.AcceptAsync(view, Add);
        var rows = await GuidePages.ReadAsync(page.Answer);
        Interface.Click(view, "Save as view");
        GuidePages.Enter(view, "Name of the view", "places");
        await GuidePages.AcceptAsync(view, "Create view");
        await Assert.That(await SessionReader.TextAsync(session, "SELECT * FROM places")).IsEqualTo(rows);
        Interface.Click(view, "Open in editor");
        await Assert.That(Interface.Find<QueryView>(view).Sql).IsEqualTo($"{page.Answer.Sql};");
    });

    /// <summary>Removing a table also removes the parts that need it, and the keyboard stays in the section.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RemovesATableWithItsParts() => Interface.RunAsync(static async view =>
    {
        _ = await GuidePages.OpenSampleAsync(view);
        var page = await OpenAsync(view);
        Interface.Type(view, Orders);
        Interface.Press(view, PhysicalKey.Enter);
        Interface.Click(view, "Add stores");
        Interface.Click(view, Columns);
        GuidePages.Check(view, "orders.id", "stores.city");
        await GuidePages.AcceptAsync(view, Add);
        await Assert.That(page.Question.Fields.Count).IsEqualTo(Both);
        Interface.Click(view, "Remove stores");
        await Assert.That(page.Question.Tables.Count).IsEqualTo(1);
        await Assert.That(page.Question.Fields[0].Label).IsEqualTo("id");
        await Assert.That(page.Question.Fields.Count).IsEqualTo(1);
        await Assert.That(Interface.NameOf((Button)Interface.Focused(view)!)).IsEqualTo("Other table…");
        await GuidePages.AnsweredAsync(page.Answer);
        await Assert.That(page.Answer.Current!.Failure).IsNull();
    });

    /// <summary>The page fits into small and large windows in both themes, while it is empty and with every part.</summary>
    /// <param name="width">Window width.</param>
    /// <param name="height">Window height.</param>
    /// <param name="theme">Theme.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(typeof(GuideWindows), nameof(GuideWindows.All))]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task Fits(int width, int height, string theme) => Interface.RunAsync(
        settings => settings with { Theme = Enum.Parse<ThemeChoice>(theme) },
        async (_, view) =>
        {
            await GuidePages.OpenSampleAsync(view);
            Interface.Resize(view, width, height);
            var page = await OpenAsync(view);
            await GuidePages.CheckLayoutAsync(page.View, "empty question");
            page.Change(new([])
            {
                Tables =
                [
                    new(Lines, Lines, "main"),
                    new(Orders, Orders, "main") { Links = [new(new(Lines, "order_id"), "id")], KeepsAll = true },
                ],
                Fields =
                [
                    new(Status) { Column = new(Orders, Status) },
                    new("A total with a very long name that does not fit into the list") { Column = new(Lines, "quantity"), Total = TotalKind.Sum },
                ],
                Filters = [new(FilterOperator.OneOf, ["paid", "sent", "returned", "canceled", "delivered"]) { Column = new(Orders, Status) }],
                Sorts = [new(Status, true)],
                Limit = Rows,
            });
            await GuidePages.AnsweredAsync(page.Answer);
            await GuidePages.CheckLayoutAsync(page.View, "question");
            Interface.Click(view, Columns);
            await GuidePages.CheckLayoutAsync(view.Shell.Dialogs, "columns");
            await GuidePages.EscapeAsync(view);
            Interface.Click(view, Total);
            await GuidePages.ChooseAsync(view, Of, Calculated);
            await GuidePages.CheckLayoutAsync(view.Shell.Dialogs, "total");
            await GuidePages.EscapeAsync(view);
            Interface.Click(view, Condition);
            await GuidePages.CheckLayoutAsync(view.Shell.Dialogs, "condition");
            await GuidePages.EscapeAsync(view);
            var layout = Interface.Find<AskLayout>(view);
            if (layout.IsCompact)
            {
                layout.Reveal(true);
                Interface.Resize(view, width, height);
                await GuidePages.CheckLayoutAsync(page.View, "answer");
            }
        });

    /// <summary>A total of millions of rows waits until the user starts it, but the first rows of the table appear at once.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task WaitsForLargeTables() => Interface.RunAsync(static async view =>
    {
        const string large = "measurements";
        var session = await GuidePages.OpenSampleAsync(view);
        _ = await session.ExecuteAsync($"CREATE TABLE {large} AS SELECT i AS id, i % 7 AS place FROM generate_series(1, 2100000) AS g(i)", CancellationToken.None);
        var page = await OpenAsync(view);
        Interface.Type(view, large);
        Interface.Press(view, PhysicalKey.Enter);
        await GuidePages.AnsweredAsync(page.Answer);
        page.Change(page.Question with { Fields = [new("rows") { Total = TotalKind.Rows }] });
        await Assert.That(GuidePages.Texts(page.Answer)).Contains("Press F5 to start.");
        await Assert.That(page.Answer.IsAnswered).IsFalse();
        Interface.Press(view, PhysicalKey.F5);
        await Assert.That(await GuidePages.ReadAsync(page.Answer)).IsEqualTo("2100000");
    });

    /// <summary>The searched text and the selected table stay when F5 reads the tables again.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task KeepsTheSearchedTable() => Interface.RunAsync(static async view =>
    {
        _ = await GuidePages.OpenSampleAsync(view);
        var page = await OpenAsync(view);
        Interface.Type(view, "order");
        Interface.Press(view, PhysicalKey.ArrowDown);
        var selected = Selected();
        Interface.Press(view, PhysicalKey.F5);
        await page.Ready;
        await Assert.That(Selected()).IsEqualTo(selected);
        Interface.Type(view, "s");
        await Assert.That((Interface.Focused(view) as TextBox)?.Text).IsEqualTo(Orders);
        await Assert.That(FocusFinder.Focus(Interface.Find<ListBox>(page.View))).IsTrue();
        Interface.Press(view, PhysicalKey.F5);
        await page.Ready;
        await Assert.That(FocusFinder.IsWithin(page.View)).IsTrue();
        Interface.Press(view, PhysicalKey.Enter);
        await Assert.That(page.Question.Tables[0].Name).IsEqualTo(Orders);

        string? Selected() => (Interface.Find<SearchList>(page.View).Selected as TableModel)?.Item.Name;
    });

    /// <summary>The user finishes a choice in an open list although F5 has read the tables again meanwhile.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task OpenListStaysAfterARead() => Interface.RunAsync(static async view =>
    {
        const int largest = 1000;
        var reads = 0;
        var second = new TaskCompletionSource<IReadOnlyList<TableModel>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var page = OpenSaved(view, new(() => Interlocked.Increment(ref reads) == 1 ? Task.FromResult<IReadOnlyList<TableModel>>([CatalogSession.Table(Orders, 1)]) : second.Task));
        await page.Ready;
        page.View.UpdateLayout();
        await Assert.That(page.HandleKey(Key.F5, KeyModifiers.None)).IsTrue();
        var limits = Interface.Find<ComboBox>(page.View, static box => Avalonia.Automation.AutomationProperties.GetName(box) == RowCount);
        await Assert.That(limits.Focus()).IsTrue();
        limits.IsDropDownOpen = true;
        view.UpdateLayout();
        await Assert.That(limits.ContainerFromIndex(limits.ItemCount - 1)!.Focus()).IsTrue();
        second.SetResult([CatalogSession.Table(Orders, 1)]);
        await page.Ready;
        await Assert.That(limits.IsDropDownOpen).IsTrue();
        Interface.Press(Interface.Focused(view)!, PhysicalKey.Enter);
        await Assert.That(page.Question.Limit).IsEqualTo(largest);
    });

    /// <summary>A failed F5 is reported and leaves the question, which can be changed as before.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task QuestionStaysAfterAFailedRead() => Interface.RunAsync(static async view =>
    {
        const string problem = "The source is away.";
        var reads = 0;
        var page = OpenSaved(view, new(() => Interlocked.Increment(ref reads) == 1
            ? Task.FromResult<IReadOnlyList<TableModel>>([CatalogSession.Table(Orders, 1)])
            : Task.FromException<IReadOnlyList<TableModel>>(new InvalidOperationException(problem))));
        await page.Ready;
        page.View.UpdateLayout();
        var total = Interface.Find<Button>(page.View, static button => button.Content is Total);
        await Assert.That(total.Focus()).IsTrue();
        await Assert.That(page.HandleKey(Key.F5, KeyModifiers.None)).IsTrue();
        await page.Ready;
        await Assert.That(view.Shell.Work.Latest.Value.Text).Contains(problem);
        await Assert.That(total.IsFocused).IsTrue();
        Interface.Press(view, PhysicalKey.Enter);
        await Interface.UntilAsync(() => view.Shell.Dialogs.IsOpen);
        await GuidePages.EscapeAsync(view);
    });

    /// <summary>Several saved questions are deleted one after another with the keyboard, which stays in the list.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task DeletesOneQuestionAfterAnother() => Interface.RunAsync(static async view =>
    {
        const string first = "Zebra one";
        const string second = "Zebra two";
        _ = await GuidePages.OpenSampleAsync(view);
        var page = await OpenAsync(view);
        Interface.Type(view, Orders);
        Interface.Press(view, PhysicalKey.Enter);
        foreach (var name in (string[])[first, second])
        {
            var saving = page.SaveAsync();
            await Interface.UntilAsync(() => view.Shell.Dialogs.IsOpen);
            GuidePages.Enter(view, "Name", name);
            await GuidePages.AcceptAsync(view, "Save");
            await saving;
        }

        await view.Shell.Commands.RunAsync(GuidePages.Tasks);
        Interface.Type(view, "zebra");
        Interface.Press(view, PhysicalKey.Tab);
        var tasks = view.Shell.Pages.Current!.View;
        var list = Interface.Find<ListBox>(tasks);
        await Assert.That(list.ItemCount).IsEqualTo(Both);
        await Assert.That(((GuideEntry)list.SelectedItem!).Title).IsEqualTo(first);
        Interface.Press(view, PhysicalKey.Delete);
        await GuidePages.AcceptAsync(view, "Delete question");
        await Interface.UntilAsync(() => list.ItemCount == 1);
        await Assert.That(FocusFinder.IsWithin(list)).IsTrue();
        await Assert.That(((GuideEntry)list.SelectedItem!).Title).IsEqualTo(second);
        Interface.Press(view, PhysicalKey.Delete);
        await Assert.That(GuidePages.Texts(view.Shell.Dialogs)).Contains(second);
        await GuidePages.EscapeAsync(view);
    });

    /// <summary>F5 starts the answer about a large table also when it is pressed while the tables are read.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task AnswersALargeTableAfterTheRead() => Interface.RunAsync(static async view =>
    {
        const long large = 5_000_000;
        var tables = new TaskCompletionSource<IReadOnlyList<TableModel>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var page = OpenSaved(view, new(() => tables.Task));
        await Assert.That(page.HandleKey(Key.F5, KeyModifiers.None)).IsTrue();
        tables.SetResult([CatalogSession.Table(Orders, large)]);
        await Interface.UntilAsync(() => page.Answer.Current?.Sql.Contains(Orders, StringComparison.Ordinal) == true);
    });

    /// <summary>Opens a saved question about the number of orders.</summary>
    /// <param name="view">Main view.</param>
    /// <param name="session">Source with the table of the orders.</param>
    /// <returns>The page, whose tables are not read yet.</returns>
    private static QuestionPage OpenSaved(MainView view, CatalogSession session)
    {
        const string key = "question";
        var question = new Question([new(Orders, Orders, "main")]) { Fields = [new("rows") { Total = TotalKind.Rows }] };
        var saved = new SavedQuestion(key, session.Name, session.Location, question);
        return view.Shell.Pages.Open(key, () => QuestionPage.Create(view.Shell, new(session, SqlFlavor.Native), new(null), key, saved));
    }

    /// <summary>Opens a new question about the selected source.</summary>
    /// <param name="view">Main view.</param>
    /// <returns>The page.</returns>
    private static async Task<QuestionPage> OpenAsync(MainView view)
    {
        await view.Shell.Commands.RunAsync(Ask);
        var page = (QuestionPage)view.Shell.Pages.Current!;
        await page.Ready;
        return page;
    }
}
