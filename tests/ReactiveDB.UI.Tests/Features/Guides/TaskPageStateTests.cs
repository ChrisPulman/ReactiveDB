// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Microsoft.Data.Sqlite;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Guides;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Features.Guides;
using ReactiveDB.UI.Features.Queries;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.Tests.Data;
using ReactiveDB.UI.Tests.Features.Design;
using ReactiveDB.UI.Tests.Views;
using ReactiveDB.UI.Views;
using ReactiveDB.UI.Views.Guides;
using ReactiveUI.Primitives;

namespace ReactiveDB.UI.Tests.Features.Guides;

/// <summary>Changes the choices of a task, repeats failed changes and closes pages during their work.</summary>
public sealed class TaskPageStateTests
{
    /// <summary>Searched words of the removal of old rows.</summary>
    private const string OldRows = "archive old rows";

    /// <summary>Name of the first choice of a task.</summary>
    private const string Table = "Table";

    /// <summary>Searched words of the task that adds a key.</summary>
    private const string Numbering = "number the rows";

    /// <summary>Table with old rows.</summary>
    private const string Orders = "orders";

    /// <summary>Searched words of the task that replaces texts.</summary>
    private const string Replacement = "find and replace";

    /// <summary>Button that takes a change back.</summary>
    private const string Undo = "Undo";

    /// <summary>Button that replaces a word in the titles of products.</summary>
    private const string ChangeEight = "Change 8 rows";

    /// <summary>Message after the replaced word has returned.</summary>
    private const string Restored = "8 rows restored";

    /// <summary>Input of a search.</summary>
    private const string WordsToFind = "Words to find";

    /// <summary>Searched words of the task that finds words.</summary>
    private const string Search = "search texts";

    /// <summary>Table with texts and prices.</summary>
    private const string Products = "products";

    /// <summary>Number of times that a refused change is tried.</summary>
    private const int Attempts = 2;

    /// <summary>Longest wait for another change.</summary>
    private static readonly TimeSpan Limit = TestHangGuard.Duration;

    /// <summary>The number of missing values beside a column follows a change and its undo.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task CountsMissingValuesAgain() => Interface.RunAsync(static async view =>
    {
        const string missing = "3 empty";
        const string filled = "0 empty";
        var session = await GuidePages.OpenSampleAsync(view);
        _ = await session.ExecuteAsync("UPDATE products SET category = NULL WHERE id < 4", CancellationToken.None);
        var page = await GuidePages.OpenTaskAsync(view, "missing values");
        await GuidePages.ChooseAsync(view, Table, Products);
        await Interface.UntilAsync(() => GuidePages.Texts(page.View).Contains(missing, StringComparison.Ordinal) && GuidePages.HasButton(view, "Change 3 rows…"));
        Interface.Click(view, "Change 3 rows…");
        await Interface.UntilAsync(() => view.Shell.Dialogs.IsOpen);
        await GuidePages.AcceptAsync(view, "Change 3 rows");
        await Interface.UntilAsync(() => GuidePages.Texts(page.View).Contains(filled, StringComparison.Ordinal));
        Interface.Click(view, Undo);
        await Interface.UntilAsync(() => GuidePages.Texts(page.View).Contains(missing, StringComparison.Ordinal));
    });

    /// <summary>Another table can be chosen, its rows are counted again after every choice, and a refused change can be repeated.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ArchivesTheRowsOfAnotherTable() => Interface.RunAsync(static async view =>
    {
        const string refusal = "still refer to";
        const string counts = "SELECT count(*) FROM orders WHERE placed < TIMESTAMP '2099-01-01 00:00:00'";
        var session = await GuidePages.OpenSampleAsync(view);
        var all = await SessionReader.TextAsync(session, counts);
        var page = await GuidePages.OpenTaskAsync(view, OldRows);
        await GuidePages.ChooseAsync(view, Table, Orders);
        await GuidePages.ChooseAsync(view, "Unit", "days");
        GuidePages.Enter(view, "Older than", "1");
        await Interface.UntilAsync(() => GuidePages.HasButton(view, $"Delete {Number(all)} rows…"));
        Interface.Click(Interface.Find<CheckBox>(page.View, static box => box.IsEffectivelyVisible));
        await Interface.UntilAsync(() => GuidePages.HasButton(view, $"Archive {Number(all)} rows…"));
        for (var attempt = 1; attempt <= Attempts; attempt++)
        {
            Interface.Click(view, $"Archive {Number(all)} rows…");
            await Interface.UntilAsync(() => view.Shell.Dialogs.IsOpen);
            await GuidePages.AcceptAsync(view, $"Archive {Number(all)} rows");
            await Interface.UntilAsync(() => view.Shell.Work.Latest.Value.IsError);
            await Assert.That(view.Shell.Work.Latest.Value.Text).Contains(refusal);
            view.Shell.Work.Report(string.Empty);
        }

        const string tables = "SELECT count(*) FROM information_schema.tables WHERE table_name = 'orders_archive'";
        await Assert.That(await SessionReader.TextAsync(session, tables)).IsEqualTo("0");
        await Assert.That(await SessionReader.TextAsync(session, counts)).IsEqualTo(all);
    });

    /// <summary>A page that was opened before knows a key that another page has added, and keeps its table.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task KnowsAKeyOfAnotherPage() => Interface.RunAsync(static async view =>
    {
        const string duplicates = "remove duplicates";
        const string readings = "readings";
        _ = await GuidePages.OpenSampleAsync(view);
        var page = await GuidePages.OpenTaskAsync(view, duplicates);
        await Assert.That(GuidePages.Texts(page.Answer)).DoesNotContain("needs a key column first");
        await GuidePages.ChooseAsync(view, Table, readings);
        await Interface.UntilAsync(() => GuidePages.Texts(page.Answer).Contains("needs a key column first", StringComparison.Ordinal));
        _ = await GuidePages.OpenTaskAsync(view, Numbering);
        const string action = "Number the rows of readings";
        await Interface.UntilAsync(() => GuidePages.HasButton(view, $"{action}…"));
        Interface.Click(view, $"{action}…");
        await Interface.UntilAsync(() => view.Shell.Dialogs.IsOpen);
        await GuidePages.AcceptAsync(view, action);
        await Interface.UntilAsync(() => view.Shell.Work.Latest.Value.Text == "readings has the key id now");
        _ = await GuidePages.OpenTaskAsync(view, duplicates);
        await Interface.UntilAsync(() => page.Script?.Meaning.StartsWith("Rows of readings", StringComparison.Ordinal) == true);
    });

    /// <summary>Everything that was typed and chosen stays, and typing goes on, when another table appears in the source.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task KeepsTheFieldsWhenATableAppears() => Interface.RunAsync(static async view =>
    {
        const string added = "zebras";
        var session = await GuidePages.OpenSampleAsync(view);
        var page = await GuidePages.OpenTaskAsync(view, Search);
        await GuidePages.ChooseAsync(view, Table, Products);
        await GuidePages.ChooseAsync(view, "Find rows with", "any of the words");
        await Interface.UntilAsync(() => Interface.Find<ColumnPicker>(page.View).Selected is ["title", "category"]);
        Toggle(view, "category");
        GuidePages.Enter(view, WordsToFind, "honey");
        _ = await session.ExecuteAsync($"CREATE TABLE {added}(id INTEGER PRIMARY KEY, stripes VARCHAR)", CancellationToken.None);
        await view.Shell.RefreshAsync(session);
        await page.Ready;
        var tables = Interface.Find<ComboBox>(page.View, static box => Avalonia.Automation.AutomationProperties.GetName(box) == Table);
        await Assert.That(Array.Exists([.. tables.Items], static item => item?.ToString() == added)).IsTrue();
        Interface.Type(view, " jam");
        await Interface.UntilAsync(() => page.Script?.Meaning == "Rows of products with honey or jam in title.");
    });

    /// <summary>A table that is chosen at the end of another change stays, and its button tells that it has to wait.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task KeepsAChoiceMadeDuringAChange() => Interface.RunAsync(static async view =>
    {
        const string first = "loose";
        const string second = "wild";
        const string action = "Number the rows of";
        var session = await GuidePages.OpenSampleAsync(view);
        _ = await session.ExecuteAsync($"CREATE TABLE {first} (name VARCHAR); CREATE TABLE {second} (name VARCHAR); INSERT INTO {first} VALUES ('a')", CancellationToken.None);
        var page = await GuidePages.OpenTaskAsync(view, Numbering);
        await GuidePages.ChooseAsync(view, Table, first);
        await Interface.UntilAsync(() => GuidePages.HasButton(view, $"{action} {first}…"));
        var answer = string.Empty;
        using var refreshed = view.Shell.Refreshed.Subscribe(_ =>
        {
            // The change is made here, and the page does not know it yet.
            var tables = Tables(page);
            tables.SelectedItem = Array.Find([.. tables.Items], static item => item?.ToString() == second);
            Interface.Click(view, $"{action} {second}…");
            answer = view.Shell.Work.Latest.Value.Text;
        });
        Interface.Click(view, $"{action} {first}…");
        await Interface.UntilAsync(() => view.Shell.Dialogs.IsOpen);
        await GuidePages.AcceptAsync(view, $"{action} {first}");
        await Interface.UntilAsync(() => !Array.Exists([.. Tables(page).Items], static item => item?.ToString() == first));
        await Assert.That(page.Script?.Change?.Table.Item.Name).IsEqualTo(second);
        await Assert.That(answer).StartsWith("The earlier change of this page has not ended.");
        await Assert.That(view.Shell.Dialogs.IsOpen).IsFalse();
    });

    /// <summary>A button that is held down while the page takes a change back keeps its place and its click, although the button for that disappears before it.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task HeldActionKeepsItsClick() => Interface.RunAsync(static async view =>
    {
        _ = await GuidePages.OpenSampleAsync(view);
        var page = await GuidePages.OpenTaskAsync(view, Replacement);
        await FillReplacementAsync(view);
        await ChangeAsync(view, ChangeEight);
        await Interface.UntilAsync(() => page.Answer is { IsAnswered: true, Results.Selected.Rows.Count: 0 });
        var open = Interface.Find<Button>(page.View, static button => button.Content is "Open in editor");
        var window = TopLevel.GetTopLevel(view)!;
        Rect? place = null;

        // The change is taken back, but the page does not show that yet. A count that ends now can still move the button, so the space bar holds it.
        using var refreshed = view.Shell.Refreshed.Subscribe(_ => place ??= Hold());
        Interface.Click(view, Undo);
        await Interface.UntilAsync(() => page.Answer is { IsAnswered: true, Results.Selected.Rows.Count: > 0 });
        Interface.Draw();
        await Assert.That(open.IsPressed).IsTrue();
        await Assert.That(open.Bounds).IsEqualTo(place!.Value);
        window.KeyReleaseQwerty(PhysicalKey.Space, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        await Assert.That(view.Shell.Pages.Current).IsTypeOf<QueryPage>();
        view.Shell.Pages.Activate(page);
        await Assert.That(GuidePages.HasButton(view, Undo)).IsFalse();

        Rect Hold()
        {
            Interface.Focus(open);
            window.KeyPressQwerty(PhysicalKey.Space, RawInputModifiers.None);
            Interface.Draw();
            return open.Bounds;
        }
    });

    /// <summary>The keyboard stays in the page when the button that made a change has nothing more to do.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task KeyboardStaysAfterTheChange() => Interface.RunAsync(static async view =>
    {
        _ = await GuidePages.OpenSampleAsync(view);
        var page = await GuidePages.OpenTaskAsync(view, Replacement);
        await FillReplacementAsync(view);
        var change = Interface.Find<Button>(page.View, static button => button.Content is $"{ChangeEight}…");
        Interface.Focus(change);
        Interface.Press(view, PhysicalKey.Enter);
        await Interface.UntilAsync(() => view.Shell.Dialogs.IsOpen);
        await GuidePages.AcceptAsync(view, ChangeEight);
        await Interface.UntilAsync(() => page.Answer.IsAnswered && GuidePages.HasButton(view, Undo) && !change.IsEnabled);
        await Assert.That(FocusFinder.IsWithin(page.View)).IsTrue();
    });

    /// <summary>A table and a name that are entered while the tables are read again after a change stay, and the next change uses them.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task KeepsChoicesMadeDuringTheRead() => Interface.RunWithFilesAsync(static async (view, directory) =>
    {
        const string first = "loose";
        const string second = "wild";
        const string column = "number";
        const string action = $"Number the rows of {first}";
        var text = $"Data Source={Path.Combine(directory.Path, "tables.db")};Default Timeout=60";
        await using var session = new ProviderSession(ProviderDialect.Sqlite, text, "tables", directory.Path);
        _ = await session.ExecuteAsync($"CREATE TABLE {first} (name TEXT); CREATE TABLE tame (name TEXT); CREATE TABLE {second} (name TEXT)", CancellationToken.None);
        var usual = GuideCatalog.Find("add-key")!;
        var task = usual with
        {
            Write = (form, values) =>
            {
                var script = usual.Write(form, values);
                var table = script.Change!.Table.Item.Name;
                return script with { Change = script.Change with { Statements = [$"DROP TABLE {table}", $"CREATE TABLE {table} (id INTEGER PRIMARY KEY, name TEXT)"] } };
            },
        };
        var page = view.Shell.Pages.Open("task", () => TaskPage.Create(view.Shell, new(session, SqlFlavor.Native), task, "task", null));
        await page.Ready;
        await Interface.UntilAsync(() => GuidePages.HasButton(view, $"{action}…"));

        // Another program keeps the file for itself, so that the read after the change waits.
        await using var other = new SqliteConnection($"{text};Pooling=False");
        await other.OpenAsync();
        using var refreshed = view.Shell.Refreshed.Subscribe(_ => Reserve(other));
        Interface.Click(view, $"{action}…");
        await Interface.UntilAsync(() => view.Shell.Dialogs.IsOpen);
        await GuidePages.AcceptAsync(view, action);
        await Interface.UntilAsync(() => !page.Ready.IsCompleted);
        await GuidePages.ChooseAsync(view, Table, second);
        GuidePages.Enter(view, "Name of the new column", column);
        await other.CloseAsync();
        await page.Ready;
        await Assert.That(Tables(page).SelectedItem?.ToString()).IsEqualTo(second);
        await Assert.That(page.Script?.Change?.Table.Item.Name).IsEqualTo(second);
        await Assert.That(page.Script!.Query).Contains(column);
        await Assert.That((Interface.Focused(view) as TextBox)?.Text).IsEqualTo(column);
        _ = await view.Shell.Pages.CloseAsync(page);
    });

    /// <summary>F5 reads the tables again after the first read has failed.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ReadsTheTablesAfterAFailure() => Interface.RunAsync(static async view =>
    {
        const string problem = "The source is away.";
        var page = Open(view, Answers(Task.FromException<IReadOnlyList<TableModel>>(new IOException(problem)), CatalogSession.Table(Orders, 1)));
        await page.Ready;
        await Assert.That(GuidePages.Texts(page.Answer)).Contains(problem);
        await Assert.That(page.HandleKey(Key.F5, KeyModifiers.None)).IsTrue();
        await page.Ready;
        await Assert.That(Offered(page)).IsEqualTo(Orders);
    });

    /// <summary>A table that appears while the tables are read is offered too.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task OffersATableThatAppearsDuringTheRead() => Interface.RunAsync(static async view =>
    {
        var first = new TaskCompletionSource<IReadOnlyList<TableModel>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var session = Answers(first.Task, CatalogSession.Table(Orders, 1), CatalogSession.Table(Products, 1));
        var page = Open(view, session);
        await view.Shell.RefreshAsync(session);
        first.SetResult([CatalogSession.Table(Orders, 1)]);
        await page.Ready;
        await Assert.That(Offered(page)).IsEqualTo($"{Orders} {Products}");
    });

    /// <summary>The columns that tell where a value belongs stay at first when columns become rows.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task KeepsTheColumnsOfAValue() => Interface.RunAsync(static async view =>
    {
        _ = await GuidePages.OpenSampleAsync(view);
        var page = await GuidePages.OpenTaskAsync(view, "turn columns into rows");
        _ = await GuidePages.ReadAsync(page.Answer);
        await Assert.That(string.Join(' ', page.Answer.Results.Selected!.Rows!.Columns.Current)).IsEqualTo("store_id at name value");
    });

    /// <summary>The second column of a comparison is another one than the first, although both lists are read at the same time.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ComparesDifferentColumns() => Interface.RunAsync(static async view =>
    {
        _ = await GuidePages.OpenSampleAsync(view);
        var page = await GuidePages.OpenTaskAsync(view, "relation between two");
        await Interface.UntilAsync(() => page.Script?.Meaning.StartsWith("How visitors changes with temperature.", StringComparison.Ordinal) == true);
        await GuidePages.ChooseAsync(view, Table, "order_lines");
        await Interface.UntilAsync(() => page.Script is { } script && (script.Meaning.StartsWith("How price changes with quantity.", StringComparison.Ordinal)
            || script.Meaning.StartsWith("How quantity changes with price.", StringComparison.Ordinal)));
        await GuidePages.ChooseAsync(view, Table, "customers");
        await Interface.UntilAsync(() => page.Script?.Meaning.StartsWith("How id changes with id.", StringComparison.Ordinal) == true);
        await GuidePages.ChooseAsync(view, Table, Orders);
        await Interface.UntilAsync(() => page.Script?.Meaning.StartsWith("How customer_id changes with id.", StringComparison.Ordinal) == true);
    });

    /// <summary>A search tells that it needs an index instead of reporting a failure, and answers after the index was created.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ExplainsAMissingIndex() => Interface.RunAsync(static async view =>
    {
        const string create = "Create the search index";
        _ = await GuidePages.OpenSampleAsync(view);
        var page = await GuidePages.OpenTaskAsync(view, Search);
        await GuidePages.ChooseAsync(view, Table, Products);
        GuidePages.Enter(view, WordsToFind, "honey");
        await Interface.UntilAsync(() => GuidePages.HasButton(view, create));
        await Assert.That(GuidePages.Texts(page.Answer)).DoesNotContain("Failed");
        await Assert.That(GuidePages.Texts(page.Answer)).Contains("products has no search index yet.");
        Interface.Click(view, create);
        await Interface.UntilAsync(() => page.Answer.IsAnswered);
        await Assert.That(await GuidePages.ReadAsync(page.Answer)).Contains("Green [honey]");
    });

    /// <summary>A search in a column that the index does not have offers to replace the index, and other columns need no change of it.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task SearchesOnlyTheChosenColumns() => Interface.RunAsync(static async view =>
    {
        const string replace = "Replace the search index";
        const string script = """
            CREATE TABLE plants(id INTEGER PRIMARY KEY, title VARCHAR, note VARCHAR, place VARCHAR);
            INSERT INTO plants VALUES (1, 'red rose', 'likes sun', 'yard'), (2, 'green fern', 'no red light', 'cellar');
            PRAGMA create_fts_index('plants', 'id', 'title', 'note');
            """;
        _ = await DesignWindow.OpenAsync(view, script);
        var page = await GuidePages.OpenTaskAsync(view, Search);
        GuidePages.Enter(view, WordsToFind, "red");
        await Interface.UntilAsync(() => GuidePages.HasButton(view, replace));
        await Assert.That(GuidePages.Texts(page.Answer)).Contains("The search index of plants does not have all selected columns.");
        Toggle(view, "place");
        await Interface.UntilAsync(() => page.Answer.IsAnswered);
        await Assert.That(GuidePages.HasButton(view, replace)).IsFalse();
        await Assert.That(await GuidePages.ReadAsync(page.Answer)).Contains("[red] rose").And.Contains("no [red] light");
        Toggle(view, "note");
        await Interface.UntilAsync(() => page.Answer.IsAnswered && page.Script?.Query.Contains("fields := 'title'", StringComparison.Ordinal) == true);
        await Assert.That(await GuidePages.ReadAsync(page.Answer)).Contains("[red] rose").And.DoesNotContain("light");
        Toggle(view, "place");
        await Interface.UntilAsync(() => GuidePages.HasButton(view, replace));
        Interface.Click(view, replace);
        await Interface.UntilAsync(() => page.Answer.IsAnswered);
        GuidePages.Enter(view, WordsToFind, "yard fern");
        await GuidePages.ChooseAsync(view, "Find rows with", "any of the words");
        await Interface.UntilAsync(() => page.Answer.IsAnswered && page.Script?.Query.Contains("conjunctive := false", StringComparison.Ordinal) == true);
        await Assert.That(page.Script!.Meaning).IsEqualTo("Rows of plants with yard or fern in title and place.");
        await Assert.That(await GuidePages.ReadAsync(page.Answer)).Contains("red rose … [yard]").And.Contains("green [fern]");
    });

    /// <summary>Spaces belong to a separator and to the text that replaces another one.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task KeepsSpaces() => Interface.RunAsync(static async view =>
    {
        _ = await GuidePages.OpenSampleAsync(view);
        var page = await GuidePages.OpenTaskAsync(view, "combine rows into one");
        await Interface.UntilAsync(() => page.Script is not null);
        await Assert.That(page.Script!.Query).Contains("', '");
        page = await GuidePages.OpenTaskAsync(view, Replacement);
        GuidePages.Enter(view, "Find", "customer");
        GuidePages.Enter(view, "Replace by", " ");
        await Interface.UntilAsync(() => page.Script?.Query.Contains("'customer'", StringComparison.Ordinal) == true);
        await Assert.That(page.Script!.Query).Contains("' '");
    });

    /// <summary>The question about a change takes the keyboard when the user has pressed its button again while the rows were counted, and not after another key.</summary>
    /// <param name="again">Whether the button is pressed again.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task SecondPressWaitsForTheQuestion(bool again) => Interface.RunAsync(async view =>
    {
        const string script = "CREATE TABLE products (id INTEGER PRIMARY KEY, title VARCHAR); INSERT INTO products SELECT i, 'Green ' || i FROM generate_series(1, 8) AS g(i)";
        var session = await DesignWindow.OpenHeldAsync(view, script);
        await Open(view, session, "find-replace").Ready;
        await FillReplacementAsync(view);
        var counting = session.Hold(nameof(IDataSession.ExecuteAsync));
        Interface.Click(view, $"{ChangeEight}…");
        await Interface.UntilAsync(() => counting.IsReached);

        // Two clicks at once would be a double-click, which is one step.
        Interface.Press(view, again ? PhysicalKey.Space : PhysicalKey.F8);
        counting.Open();
        await Interface.UntilAsync(() => view.Shell.Dialogs.IsOpen);
        Dispatcher.UIThread.RunJobs();
        await Assert.That(Interface.Focused(view) is TextBox or Button).IsEqualTo(again);
    });

    /// <summary>The question about many rows opens while the user continues elsewhere. Keys that are not meant for it change nothing.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task LateQuestionChangesNothing() => Interface.RunAsync(static async view =>
    {
        var session = await GuidePages.OpenSampleAsync(view);
        await EnterReplacementAsync(view);
        using var typing = Interface.ContinueDuring(view.Shell, "Counting rows");
        Interface.Click(view, $"{ChangeEight}…");
        await Interface.UntilAsync(() => view.Shell.Dialogs.IsOpen);
        Interface.Press(view, PhysicalKey.Space);
        Interface.Press(view, PhysicalKey.Enter);
        await Assert.That(view.Shell.Dialogs.IsOpen).IsTrue();
        Interface.Press(view, PhysicalKey.Escape);
        Interface.Press(view, PhysicalKey.Escape);
        await Interface.UntilAsync(() => !view.Shell.Dialogs.IsOpen);
        await Assert.That(await SessionReader.TextAsync(session, "SELECT count(*) FILTER (title LIKE 'Lime%') FROM products")).IsEqualTo("0");
    });

    /// <summary>Two pages that change the same table undo their own changes, and never the later change of the other page.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task UndoesOnlyItsOwnChange() => Interface.RunAsync(static async view =>
    {
        const string addition = "change many values";
        const string state = "SELECT count(*) FILTER (title LIKE 'Lime%'), sum(price) FROM products";
        var session = await GuidePages.OpenSampleAsync(view);
        var original = await SessionReader.TextAsync(session, state);
        await EnterReplacementAsync(view);
        await ChangeAsync(view, ChangeEight);
        var replaced = await SessionReader.TextAsync(session, state);
        _ = await GuidePages.OpenTaskAsync(view, addition);
        await GuidePages.ChooseAsync(view, Table, Products);
        await GuidePages.ChooseAsync(view, "Change", "price");
        await GuidePages.ChooseAsync(view, "How", "add");
        GuidePages.Enter(view, "Value", "1");
        await ChangeAsync(view, "Change 40 rows");
        _ = await GuidePages.OpenTaskAsync(view, Replacement);
        Interface.Click(view, Undo);
        await Interface.UntilAsync(() => view.Shell.Work.Latest.Value.Text.EndsWith("changed again since then, so nothing was undone", StringComparison.Ordinal));
        _ = await GuidePages.OpenTaskAsync(view, addition);
        Interface.Click(view, Undo);
        await Interface.UntilAsync(() => view.Shell.Work.Latest.Value.Text == "40 rows restored");
        await Assert.That(await SessionReader.TextAsync(session, state)).IsEqualTo(replaced);
        _ = await GuidePages.OpenTaskAsync(view, Replacement);
        Interface.Click(view, Undo);
        await Interface.UntilAsync(() => view.Shell.Work.Latest.Value.Text == Restored);
        await Assert.That(await SessionReader.TextAsync(session, state)).IsEqualTo(original);
    });

    /// <summary>A change that another page makes at the same moment stays when a page undoes its own change.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task UndoKeepsChangesOfTheSameMoment() => Interface.RunAsync(static async view =>
    {
        const string city = "SELECT city FROM customers WHERE id = 1";
        var session = (NativeSession)await GuidePages.OpenSampleAsync(view);
        await EnterReplacementAsync(view);
        Task<long>? other = null;
        using var first = session.Undo.Entries.Subscribe(entries =>
        {
            if (entries.Count != 1 || other is not null)
            {
                return;
            }

            // The interface waits here, so that the page hears of its own change after the other one is made.
            other = Task.Run(() => session.Undo.WriteAsync("Other", [], MoveAsync, CancellationToken.None).AsTask());
            Dispatcher.UIThread.Post(WaitForTwoChanges, session, DispatcherPriority.Send);
        });
        Interface.Click(view, $"{ChangeEight}…");
        await Interface.UntilAsync(() => view.Shell.Dialogs.IsOpen);
        await GuidePages.AcceptAsync(view, ChangeEight);
        await Interface.UntilAsync(() => GuidePages.HasButton(view, Undo));
        Interface.Click(view, Undo);
        await Interface.UntilAsync(() => view.Shell.Work.Latest.Value.Text == Restored);
        await Assert.That(other is null).IsFalse();
        _ = await other!;
        await Assert.That(await SessionReader.TextAsync(session, city)).IsEqualTo("Rome");
    });

    /// <summary>A task that starts with a table reports no failure while its columns are read.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task StartsWithoutAFailure() => Interface.RunAsync(static async view =>
    {
        var session = await GuidePages.OpenSampleAsync(view);
        await view.Shell.Commands.RunAsync(GuidePages.Tasks, new(view.Shell, session, new(CatalogKind.Table, Orders, "main")));
        Interface.Type(view, OldRows);
        Interface.Press(view, PhysicalKey.Enter);
        var page = (TaskPage)view.Shell.Pages.Current!;
        await page.Ready;
        await Interface.UntilAsync(() => page.Script is not null);
        await Assert.That(view.Shell.Work.Latest.Value.Text).IsEmpty();
        await Assert.That(page.Script!.Change!.Table.Item.Name).IsEqualTo(Orders);
    });

    /// <summary>A page that closes while its change runs reports the change and no failure of the page.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ClosesDuringAChange() => Interface.RunAsync(static async view =>
    {
        var session = await GuidePages.OpenSampleAsync(view);
        _ = await session.ExecuteAsync("CREATE TABLE loose (name VARCHAR); INSERT INTO loose SELECT name FROM customers", CancellationToken.None);
        var page = await GuidePages.OpenTaskAsync(view, Numbering);
        await Interface.UntilAsync(() => page.Script is not null);
        Interface.Click(view, Interface.NameOf(Interface.Find<Button>(page.Answer, static button => button.IsEffectivelyVisible))!);
        await Interface.UntilAsync(() => view.Shell.Dialogs.IsOpen);
        var action = Interface.Find<Button>(view.Shell.Dialogs, static button => button.IsDefault);
        Interface.Click(action);
        await Assert.That(await view.Shell.Pages.CloseAsync(page)).IsTrue();
        await Interface.UntilAsync(() => view.Shell.Work.Items.Value.Count == 0 && view.Shell.Work.Latest.Value.Text.Length != 0);
        await Interface.UntilAsync(() => view.Shell.Explorer.Nodes.Count > 1);
        await Assert.That(view.Shell.Work.Latest.Value.IsError).IsFalse().Because(view.Shell.Work.Latest.Value.Text);
        await Assert.That(await SessionReader.TextAsync(session, "SELECT count(*) - count(DISTINCT id) FROM loose")).IsEqualTo("0");
    });

    /// <summary>F5 shows the answer of a question in a narrow window, as it does for a task.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ShowsTheAnswerInANarrowWindow() => Interface.RunAsync(static async view =>
    {
        const int width = 640;
        const int height = 420;
        _ = await GuidePages.OpenSampleAsync(view);
        Interface.Resize(view, width, height);
        await view.Shell.Commands.RunAsync("ask-question");
        await Interface.UntilAsync(() => Interface.Focused(view) is TextBox);
        Interface.Type(view, "stores");
        Interface.Press(view, PhysicalKey.Enter);
        var answer = Interface.Find<AskLayout>(view);
        await Assert.That(answer.IsCompact).IsTrue();
        Interface.Press(view, PhysicalKey.F5);
        await Interface.UntilAsync(() => Interface.Find<AnswerView>(view) is { IsEffectivelyVisible: true, IsAnswered: true });
    });

    /// <summary>Opens a task for a prepared source.</summary>
    /// <param name="view">Main view.</param>
    /// <param name="session">Source.</param>
    /// <param name="task">Task. The usual one numbers rows.</param>
    /// <returns>The page, whose tables are not read yet.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static TaskPage Open(MainView view, IDataSession session, string task = "add-key") =>
        view.Shell.Pages.Open("task", () => TaskPage.Create(view.Shell, new(session, SqlFlavor.Native), GuideCatalog.Find(task)!, "task", null));

    /// <summary>Creates a source whose first list of tables is another one than the later ones.</summary>
    /// <param name="first">First list, or a failure.</param>
    /// <param name="later">Tables of every later list.</param>
    /// <returns>The source.</returns>
    private static CatalogSession Answers(Task<IReadOnlyList<TableModel>> first, params TableModel[] later)
    {
        var isLater = 0;
        return new(() => Interlocked.Exchange(ref isLater, 1) == 0 ? first : Task.FromResult<IReadOnlyList<TableModel>>(later));
    }

    /// <summary>Lets nobody else read a file.</summary>
    /// <param name="connection">Connection, which keeps the file until it is closed.</param>
    private static void Reserve(SqliteConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "BEGIN EXCLUSIVE";
        _ = command.ExecuteNonQuery();
    }

    /// <summary>Finds the choice of the table.</summary>
    /// <param name="page">Page of a task.</param>
    /// <returns>The input.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static ComboBox Tables(TaskPage page) => Interface.Find<ComboBox>(page.View, static box => Avalonia.Automation.AutomationProperties.GetName(box) == Table);

    /// <summary>Lists the tables that a task offers.</summary>
    /// <param name="page">Page of a task.</param>
    /// <returns>Names separated by spaces.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Offered(TaskPage page) => string.Join(' ', Tables(page).Items);

    /// <summary>Changes the city of a customer.</summary>
    /// <param name="transaction">Transaction.</param>
    /// <param name="token">Undoes the change.</param>
    /// <returns>Completion of the statement.</returns>
    private static async ValueTask MoveAsync(DatabaseTransaction transaction, CancellationToken token) =>
        _ = await transaction.ExecuteSqlAsync("UPDATE customers SET city = 'Rome' WHERE id = 1", token);

    /// <summary>Keeps the interface busy until the undo log has two changes.</summary>
    /// <param name="session">Open database.</param>
    private static void WaitForTwoChanges(object? session)
    {
        var log = ((NativeSession)session!).Undo;
        _ = SpinWait.SpinUntil(() => log.Entries.Value.Count > 1, Limit);
    }

    /// <summary>Opens the task that replaces texts, and enters another word for one in the titles of products.</summary>
    /// <param name="view">Main view.</param>
    /// <returns>Completion when the texts are entered.</returns>
    private static async Task EnterReplacementAsync(MainView view)
    {
        _ = await GuidePages.OpenTaskAsync(view, Replacement);
        await FillReplacementAsync(view);
    }

    /// <summary>Enters another word for one in the titles of products.</summary>
    /// <param name="view">Main view with the task that replaces texts.</param>
    /// <returns>Completion when the texts are entered.</returns>
    private static async Task FillReplacementAsync(MainView view)
    {
        await GuidePages.ChooseAsync(view, Table, Products);
        await GuidePages.ChooseAsync(view, "In", "title");
        GuidePages.Enter(view, "Find", "Green");
        GuidePages.Enter(view, "Replace by", "Lime");
        await Interface.UntilAsync(() => GuidePages.HasButton(view, $"{ChangeEight}…"));
    }

    /// <summary>Selects the button of a change, confirms the change and waits until it is made.</summary>
    /// <param name="view">Main view.</param>
    /// <param name="action">What the button does.</param>
    /// <returns>Completion of the change.</returns>
    private static async Task ChangeAsync(MainView view, string action)
    {
        await Interface.UntilAsync(() => GuidePages.HasButton(view, $"{action}…"));
        Interface.Click(view, $"{action}…");
        await Interface.UntilAsync(() => view.Shell.Dialogs.IsOpen);
        await GuidePages.AcceptAsync(view, action);
        await Interface.UntilAsync(() => GuidePages.HasButton(view, Undo));
    }

    /// <summary>Selects a column of the task, or takes it out of the selection.</summary>
    /// <param name="view">Main view.</param>
    /// <param name="column">Name of the column.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static void Toggle(MainView view, string column) =>
        Interface.Click(Interface.Find<CheckBox>(view, box => box.IsEffectivelyVisible && (box.DataContext as ColumnEntry)?.Name == column));

    /// <summary>Writes a count as the interface does.</summary>
    /// <param name="count">Digits.</param>
    /// <returns>Text with separators.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Number(string count) => long.Parse(count, System.Globalization.CultureInfo.InvariantCulture).ToString("N0", System.Globalization.CultureInfo.CurrentCulture);
}
