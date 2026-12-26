// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Features.Design;
using ReactiveDB.UI.Features.Queries;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State.Design;
using ReactiveDB.UI.Tests.Data;
using ReactiveDB.UI.Tests.State.Design;
using ReactiveDB.UI.Tests.Views;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Tests.Features.Design;

/// <summary>Tests the dialogs that create, change, rename and delete entries.</summary>
public sealed class ObjectTests
{
    /// <summary>Table that another one refers to.</summary>
    private const string Customers = "customers";

    /// <summary>New name of the table.</summary>
    private const string Clients = "clients";

    /// <summary>Digits before the decimal separator that the tests compare.</summary>
    private const int Digits = 2;

    /// <summary>Position of functions for triggers in the list of kinds.</summary>
    private const int TriggerFunction = 2;

    /// <summary>Label of names.</summary>
    private const string Name = "Name";

    /// <summary>Name of the view that the tests create.</summary>
    private const string Cities = "cities";

    /// <summary>Label of queries.</summary>
    private const string Query = "Query";

    /// <summary>Name of the function that the tests create.</summary>
    private const string Gross = "gross";

    /// <summary>Command that opens the dialog of an entry.</summary>
    private const string Change = "change-entry";

    /// <summary>Command that opens the dialog of the word search.</summary>
    private const string WordSearch = "word-search-index";

    /// <summary>Name of the sequence that the tests create.</summary>
    private const string Tickets = "tickets";

    /// <summary>Button that adds an index to a table.</summary>
    private const string AddIndex = "Add index";

    /// <summary>Button that changes an index.</summary>
    private const string ChangeIndex = "Change index";

    /// <summary>Button that creates an index of words.</summary>
    private const string CreateIndex = "Create index";

    /// <summary>Button that deletes a table.</summary>
    private const string DeleteTable = "Delete table";

    /// <summary>Added trigger.</summary>
    private const string Touched = "customers_touched";

    /// <summary>Tables of the tests.</summary>
    private const string Script = """
        CREATE TABLE customers(id INTEGER PRIMARY KEY, name VARCHAR NOT NULL, city VARCHAR);
        CREATE TABLE orders(id INTEGER PRIMARY KEY, customer INTEGER REFERENCES customers(id), total DECIMAL(10,2));
        INSERT INTO customers VALUES (1, 'Ann', 'Oslo'), (2, 'Bo', 'Rome');
        """;

    /// <summary>Verifies that views are created and changed, and that wrong statements are refused.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ViewsAreCreatedAndChanged() => Interface.RunAsync(static async view =>
    {
        var session = await DesignWindow.OpenAsync(view, Script);
        await DesignWindow.RunAsync(view, "new-view", session, Item(CatalogKind.Table, Customers));
        var dialog = await DesignWindow.DialogAsync(view);
        Interface.Type(view, Cities);
        await Assert.That(Field(dialog, Query).Text).IsEqualTo("SELECT * FROM main.customers");
        Field(dialog, Query).Text = "SELECT city FROM customers";
        await DesignWindow.AcceptAsync(view, "Create view");
        await Interface.UntilAsync(() => view.Shell.Pages.Current is { Item: { Name: Cities, Kind: CatalogKind.View } });
        await DesignWindow.RunAsync(view, Change, session, Item(CatalogKind.View, Cities));
        dialog = await DesignWindow.DialogAsync(view);
        await Assert.That(Field(dialog, Query).Text).IsEqualTo("SELECT city FROM customers");
        Field(dialog, Query).Text = "DROP TABLE customers";
        Interface.Click(dialog, "Change view");
        await Interface.UntilAsync(() => DesignWindow.Texts(dialog).Contains("Enter one query", StringComparison.Ordinal));
        Field(dialog, Query).Text = "SELECT upper(city) AS town FROM customers";
        await DesignWindow.AcceptAsync(view, "Change view");
        await Assert.That(await DesignSource.ValueAsync(session, "SELECT MAX(town) FROM cities")).IsEqualTo("ROME");
    });

    /// <summary>Verifies that functions with a default value can be created, changed and used.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task FunctionsAreCreatedAndChanged() => Interface.RunAsync(static async view =>
    {
        const string body = "Expression or query";
        var session = await DesignWindow.OpenAsync(view, Script);
        await DesignWindow.RunAsync(view, "new-function", session, null);
        var dialog = await DesignWindow.DialogAsync(view);
        Interface.Type(view, Gross);
        Field(dialog, "Parameters (optional)").Text = "price DECIMAL, rate := 0.5";
        Field(dialog, body).Text = "price * (1 + rate)";
        await DesignWindow.AcceptAsync(view, "Create function");
        await Assert.That((await DesignSource.ValueAsync(session, "SELECT gross(10)"))![..Digits]).IsEqualTo("15");
        await DesignWindow.RunAsync(view, Change, session, Item(CatalogKind.Routine, Gross));
        dialog = await DesignWindow.DialogAsync(view);
        await Assert.That(Field(dialog, body).Text).Contains("price");
        Field(dialog, "Parameters (optional)").Text = "price DECIMAL";
        Field(dialog, body).Text = "price * 2";
        await DesignWindow.AcceptAsync(view, "Change function");
        await Assert.That((await DesignSource.ValueAsync(session, "SELECT gross(10)"))![..Digits]).IsEqualTo("20");
    });

    /// <summary>Verifies that sequences and schemas can be created.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task SequencesAndSchemasAreCreated() => Interface.RunAsync(static async view =>
    {
        var session = await DesignWindow.OpenAsync(view, Script);
        await DesignWindow.RunAsync(view, "new-sequence", session, null);
        _ = await DesignWindow.DialogAsync(view);
        Interface.Type(view, Tickets);
        await DesignWindow.AcceptAsync(view, "Create sequence");

        // The new sequence is shown, because the list on the left can be closed.
        await Interface.UntilAsync(() => view.Shell.Pages.Current is ObjectPage { Item.Name: Tickets });
        await Assert.That(await DesignSource.ValueAsync(session, "SELECT nextval('tickets')")).IsEqualTo("1");
        await DesignWindow.RunAsync(view, Change, session, Item(CatalogKind.Sequence, Tickets));
        var dialog = await DesignWindow.DialogAsync(view);
        var next = Field(dialog, "Next value");
        await Assert.That(next.Text).IsEqualTo("2");
        next.Text = "30";
        await DesignWindow.AcceptAsync(view, "Change sequence");
        await Assert.That(await DesignSource.ValueAsync(session, "SELECT nextval('tickets')")).IsEqualTo("30");
        await DesignWindow.RunAsync(view, "new-schema", session, null);
        _ = await DesignWindow.DialogAsync(view);
        Interface.Type(view, "archive");
        await DesignWindow.AcceptAsync(view, "Create schema");
        await Assert.That(await DesignSource.ValueAsync(session, "SELECT MIN(schema_name) FROM information_schema.schemata")).IsEqualTo("archive");
    });

    /// <summary>Verifies that an index can be added to a table and named by its columns.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task IndexesAreCreated() => Interface.RunAsync(static async view =>
    {
        var session = await DesignWindow.OpenAsync(view, Script);
        await DesignWindow.RunAsync(view, "new-index", session, Item(CatalogKind.Column, "city") with { Owner = Customers });
        var dialog = await DesignWindow.DialogAsync(view);
        await Assert.That(Field(dialog, Name).Text).IsEqualTo("customers_city_idx");
        await DesignWindow.AcceptAsync(view, AddIndex);
        await Assert.That((await DesignWindow.DescribeAsync(session, Customers)).Indexes[0].Name).IsEqualTo("customers_city_idx");
    });

    /// <summary>Verifies that an index on a function of text and on some of the rows is explained, checked, created and changed.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task IndexesOnSomeRowsAreCreated() => Interface.RunAsync(static async view =>
    {
        const string parts = "Columns and expressions";
        const string rows = "Only rows where (optional)";
        var session = await DesignWindow.OpenAsync(view, Script);
        await DesignWindow.RunAsync(view, "new-index", session, Item(CatalogKind.Column, "city") with { Owner = Customers });
        var dialog = await DesignWindow.DialogAsync(view);
        await Assert.That(DesignWindow.Texts(dialog)).Contains("A text column can be used as lower, upper, trim, ltrim or rtrim");
        await Assert.That(DesignWindow.Texts(dialog)).Contains("One column that IS NULL, that IS NOT NULL, or that equals a whole number");
        Field(dialog, parts).Text = "length(city)";
        Field(dialog, rows).Text = "id > 1";
        Interface.Click(dialog, AddIndex);
        await Interface.UntilAsync(() => DesignWindow.Texts(dialog).Contains("length(city) cannot be part of an index here.", StringComparison.Ordinal));
        await Assert.That(DesignWindow.Texts(dialog)).Contains("The condition can only be one column");
        Field(dialog, parts).Text = "lower(city), name";
        Field(dialog, rows).Text = "city is not null";
        await Assert.That(Field(dialog, Name).Text).IsEqualTo("customers_lower_city_name_idx");
        await DesignWindow.AcceptAsync(view, AddIndex);
        var index = (await DesignWindow.DescribeAsync(session, Customers)).Indexes[0];
        await Assert.That($"{index.Name}: {string.Join(", ", index.Parts)} where {index.Filter}").IsEqualTo("customers_lower_city_name_idx: LOWER(city), name where city IS NOT NULL");

        await DesignWindow.RunAsync(view, Change, session, Item(CatalogKind.Index, index.Name) with { Owner = Customers });
        dialog = await DesignWindow.DialogAsync(view);
        await Assert.That(Field(dialog, parts).Text).IsEqualTo("LOWER(city), name");
        Field(dialog, rows).Text = "id = 2";
        await DesignWindow.AcceptAsync(view, ChangeIndex);
        await Assert.That((await DesignWindow.DescribeAsync(session, Customers)).Indexes[0].Filter).IsEqualTo("id = 2");
    });

    /// <summary>Verifies that a table is renamed and deleted with the keys of the explorer, and that open pages follow.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task TablesAreRenamedAndDeleted() => Interface.RunAsync(static async view =>
    {
        var session = await DesignWindow.OpenAsync(view, Script);
        _ = await DesignWindow.OpenStructureAsync(view, session, Customers);
        await DesignWindow.RunAsync(view, CommandIds.Rename, session, Item(CatalogKind.Table, Customers));
        var dialog = await DesignWindow.DialogAsync(view);
        await Assert.That(DesignWindow.Texts(dialog)).Contains("All rows stay as they are.");
        Interface.Press(view, PhysicalKey.Enter);
        await Interface.UntilAsync(() => DesignWindow.Texts(dialog).Contains("customers is the present name.", StringComparison.Ordinal));
        Interface.Press(view, PhysicalKey.A, RawInputModifiers.Control);
        Interface.Type(view, Clients);
        Interface.Press(view, PhysicalKey.Enter);
        await Interface.UntilAsync(() => view.Shell.Pages.Current is { Item.Name: Clients });
        await Assert.That((await DesignWindow.DescribeAsync(session, "orders")).ForeignKeys[0].Target.Name).IsEqualTo(Clients);
        await DesignWindow.RunAsync(view, CommandIds.Drop, session, Item(CatalogKind.Table, Clients));
        dialog = await DesignWindow.DialogAsync(view);
        await Assert.That(DesignWindow.Texts(dialog)).Contains("clients has 2 rows. All of its data is deleted for good.");
        await Assert.That(DesignWindow.Texts(dialog)).Contains("Used by orders");
        Interface.Find<CheckBox>(dialog, static box => AutomationProperties.GetName(box)?.StartsWith("Also delete", StringComparison.Ordinal) == true).IsChecked = true;
        var delete = Interface.Find<Button>(dialog, static button => Interface.NameOf(button) == DeleteTable);
        await Assert.That(delete.IsEffectivelyEnabled).IsFalse();
        Interface.Type(view, Clients);
        await DesignWindow.AcceptAsync(view, DeleteTable);
        await Interface.UntilAsync(() => view.Shell.Pages.Items.Count == 0);
        await Assert.That((await DesignWindow.DescribeAsync(session, "orders")).ForeignKeys).IsEmpty();
    });

    /// <summary>Verifies that a renamed entry stays selected in the explorer when no page of it is open.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RenamedTablesStaySelected() => Interface.RunAsync(static async view =>
    {
        var session = await DesignWindow.OpenAsync(view, Script);
        await Interface.UntilAsync(() => Find(view, Customers) is not null);
        var item = Find(view, Customers)!.Item!;
        view.Shell.Explorer.Select(session, item);
        await DesignWindow.RunAsync(view, CommandIds.Rename, session, item);
        _ = await DesignWindow.DialogAsync(view);
        Interface.Type(view, "zz_clients");
        await DesignWindow.AcceptAsync(view, "Rename");
        await Interface.UntilAsync(() => view.Shell.Explorer.Selected?.Name == "zz_clients");
    });

    /// <summary>Verifies that an entry that the user selects while the catalog is read after a new name stays selected.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RenamedTablesLeaveTheSelection() => Interface.RunAsync(static async view =>
    {
        const string orders = "orders";
        var session = await DesignWindow.OpenHeldAsync(view, Script);
        await Interface.UntilAsync(() => Find(view, Customers) is not null);
        view.Shell.Explorer.Select(session, Find(view, Customers)!.Item!);
        await DesignWindow.RunAsync(view, CommandIds.Rename, session, Find(view, Customers)!.Item!);
        _ = await DesignWindow.DialogAsync(view);
        Interface.Type(view, Clients);
        var listing = session.Hold(nameof(ISchemaCatalog.BrowseAsync));
        Interface.Press(view, PhysicalKey.Enter);
        await Interface.UntilAsync(() => listing.IsReached && !view.Shell.Dialogs.IsOpen);
        view.Shell.Explorer.Select(session, Find(view, orders)!.Item!);
        listing.Open();
        await Interface.ReportsAsync(view.Shell.Work, "Renamed customers to clients.");
        await Assert.That(Find(view, Clients)).IsNotNull();
        await Assert.That(view.Shell.Explorer.Selected?.Name).IsEqualTo(orders);
    });

    /// <summary>Verifies that a renamed table stays selected in the explorer when its page opens again, and that a renamed index does.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RenamedEntriesWithPagesStaySelected() => Interface.RunAsync(static async view =>
    {
        const string index = "customers_city_idx";
        const string renamed = "city_idx";
        var session = await DesignWindow.OpenAsync(view, $"{Script}; CREATE INDEX {index} ON customers(city)");
        _ = await DesignWindow.OpenStructureAsync(view, session, Customers);
        await Interface.UntilAsync(() => view.Shell.Explorer.Selected?.Name == Customers);
        await RenameAsync(view, session, Clients);
        await Assert.That((view.Shell.Pages.Current?.Item?.Name, view.Shell.Explorer.Selected?.Name)).IsEqualTo((Clients, Clients));

        await view.Shell.Explorer.ToggleAsync(Find(view, Clients)!);
        await view.Shell.Explorer.ToggleAsync(Find(view, "Indexes")!);
        view.Shell.Explorer.Select(session, Find(view, index)!.Item!);
        await view.Shell.OpenAsync(session, Find(view, index)!.Item!);
        await RenameAsync(view, session, renamed);
        await Assert.That((view.Shell.Pages.Current?.Item?.Name, view.Shell.Explorer.Selected?.Name)).IsEqualTo((renamed, renamed));
    });

    /// <summary>Verifies that the menu of a page with the rows of a query has one command for a view and one for a table.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task QueriesAreSavedByOneCommand() => Interface.RunAsync(static async view =>
    {
        var session = await DesignWindow.OpenAsync(view, Script);
        view.Shell.OpenEditor!(session, "SELECT 1 AS one", null);
        var editor = (QueryPage)view.Shell.Pages.Current!;
        editor.Query.Run();
        await Interface.UntilAsync(() => (editor as IRowsOwner)?.Offer is not null);
        var target = new CommandTarget(view.Shell, session, null, editor);
        var saving = new List<string>();
        foreach (var command in view.Shell.Commands.All)
        {
            var title = command.TitleOf(target);
            var isSaving = title.EndsWith(" view…", StringComparison.Ordinal) || title.Contains(" table", StringComparison.Ordinal);
            if (isSaving && (command.Places & CommandPlaces.PageMenu) != 0 && command.IsReady(target))
            {
                saving.Add(title);
            }
        }

        await Assert.That(string.Join(' ', saving)).IsEqualTo("Save rows as a table… Save as a view…");
    });

    /// <summary>Verifies that a change which writes a table again tells that its word search is lost, and that a rejected change says what to do.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task LostWordSearchIsAnnounced() => Interface.RunAsync(static async view =>
    {
        var session = await DesignWindow.OpenAsync(view, Script);
        var item = Item(CatalogKind.Table, Customers);
        await DesignWindow.RunAsync(view, WordSearch, session, item);
        _ = await DesignWindow.DialogAsync(view);
        await DesignWindow.AcceptAsync(view, CreateIndex);
        var designer = await DesignWindow.OpenStructureAsync(view, session, Customers);
        designer.Design.Edit(null, static table => DesignEdits.Move(table, 1, 1));
        Interface.Press(view, PhysicalKey.S, RawInputModifiers.Control);
        var dialog = await DesignWindow.DialogAsync(view);
        await Assert.That(DesignWindow.Texts(dialog)).Contains("These steps delete the word search index of customers. Create it again afterwards.");
        Interface.Press(view, PhysicalKey.Escape);
        await Interface.UntilAsync(() => !view.Shell.Dialogs.IsOpen);
        Interface.Press(view, PhysicalKey.Z, RawInputModifiers.Control);
        await Assert.That(designer.Design.IsChanged).IsFalse();
        designer.Design.Edit(null, static table => DesignEdits.Rename(table, table.Columns.Count - 1, "town", SqlDialects.Native));
        Interface.Press(view, PhysicalKey.S, RawInputModifiers.Control);
        dialog = await DesignWindow.DialogAsync(view);
        await Assert.That(DesignWindow.Texts(dialog)).DoesNotContain("delete the word search index");
        Interface.Press(view, PhysicalKey.Enter);
        await Interface.UntilAsync(() => DesignWindow.Texts(dialog).Contains("The word search index of the table uses this column.", StringComparison.Ordinal));
        Interface.Press(view, PhysicalKey.Escape);
        await Interface.UntilAsync(() => !view.Shell.Dialogs.IsOpen);
        Interface.Press(view, PhysicalKey.Z, RawInputModifiers.Control);
        await DesignWindow.RunAsync(view, WordSearch, session, item);
        dialog = await DesignWindow.DialogAsync(view);
        await Assert.That(DesignWindow.Texts(dialog)).Contains("choose all of them again");
        await DesignWindow.AcceptAsync(view, ChangeIndex);
        await Interface.ReportsAsync(view.Shell.Work, "Changed the word search of customers.");
    });

    /// <summary>Verifies that all rows can be deleted without typing the name, because the change can be taken back.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RowsAreDeletedAndRestored() => Interface.RunAsync(static async view =>
    {
        var session = await DesignWindow.OpenAsync(view, Script);
        await DesignWindow.RunAsync(view, "delete-rows", session, Item(CatalogKind.Table, Customers));
        var dialog = await DesignWindow.DialogAsync(view);
        await Assert.That(DesignWindow.Texts(dialog)).Contains("customers has 2 rows. The table and its structure stay. You can take this back for 30 minutes.");
        await DesignWindow.AcceptAsync(view, "Delete all rows");
        await Assert.That(await DesignSource.ValueAsync(session, "SELECT COUNT(*) FROM customers")).IsEqualTo("0");
        _ = await session.Undo.UndoAsync(session.Undo.Entries.Value[0], CancellationToken.None);
        await Assert.That(await DesignSource.ValueAsync(session, "SELECT COUNT(*) FROM customers")).IsEqualTo("2");
    });

    /// <summary>Verifies that words are indexed, found in the order of their weight, and that the index can be deleted.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task WordsAreSearched() => Interface.RunAsync(static async view =>
    {
        var session = await DesignWindow.OpenAsync(view, Script);
        var item = Item(CatalogKind.Table, Customers);
        await DesignWindow.RunAsync(view, "search-words", session, item);
        _ = await DesignWindow.DialogAsync(view);
        await DesignWindow.AcceptAsync(view, CreateIndex);
        await Assert.That(await FullTextIndex.ExistsAsync(session, item, CancellationToken.None)).IsTrue();
        await Interface.UntilAsync(() => view.Shell.Dialogs.IsOpen);

        // The dialog promises what the words mean, so both are checked together.
        await Assert.That(DesignWindow.Texts(Interface.Find<DialogLayer>(view))).Contains("Finds the rows with all of these words, best matches first. Write OR between words to accept any of them.");
        await Assert.That(await DesignSource.ValueAsync(session, FullTextIndex.Search(item, "id", "rome oslo"))).IsNull();
        await Assert.That(await DesignSource.ValueAsync(session, FullTextIndex.Search(item, "id", "rome OR oslo"))).IsNotNull();
        Interface.Type(view, "rome");
        await DesignWindow.AcceptAsync(view, "Search");

        // Whoever searches wants the rows, not only the query that finds them.
        await Interface.UntilAsync(() => view.Shell.Pages.Current is QueryPage);
        var page = (QueryPage)view.Shell.Pages.Current!;
        await Interface.UntilAsync(() => page.Query.Current is not null);
        await Interface.UntilAsync(() => DesignWindow.Texts(view).Contains("1 row in", StringComparison.Ordinal));
        await DesignWindow.RunAsync(view, WordSearch, session, item);
        var dialog = await DesignWindow.DialogAsync(view);
        Interface.Find<CheckBox>(dialog, static box => AutomationProperties.GetName(box) == "Delete the index").IsChecked = true;
        await DesignWindow.AcceptAsync(view, ChangeIndex);
        await Assert.That(await FullTextIndex.ExistsAsync(session, item, CancellationToken.None)).IsFalse();
    });

    /// <summary>Verifies that ignored words are either entered or come from a table, and that the index uses the chosen ones.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task IgnoredWordsComeFromATable() => Interface.RunAsync(static async view =>
    {
        const string words = "Ignore these words";
        const string table = "Ignore the words of a table";
        var session = await DesignWindow.OpenAsync(view, Script);
        var item = Item(CatalogKind.Table, Customers);
        await DesignWindow.RunAsync(view, WordSearch, session, item);
        var dialog = await DesignWindow.DialogAsync(view);
        await Assert.That(DesignWindow.Texts(dialog)).Contains("They can also come from a table that has only one column, with one word in each row.");
        await Assert.That(DesignWindow.Texts(dialog)).DoesNotContain(table);
        Interface.Press(view, PhysicalKey.Escape);
        await Interface.UntilAsync(() => !view.Shell.Dialogs.IsOpen);
        _ = await session.ExecuteAsync("CREATE TABLE common(word VARCHAR); INSERT INTO common VALUES ('rome');", CancellationToken.None);
        await DesignWindow.RunAsync(view, WordSearch, session, item);
        dialog = await DesignWindow.DialogAsync(view);
        Field(dialog, words).Text = "oslo";
        await Interface.UntilAsync(() => !DesignWindow.Texts(dialog).Contains(table, StringComparison.Ordinal));
        Field(dialog, words).Text = string.Empty;
        await Interface.UntilAsync(() => DesignWindow.Texts(dialog).Contains(table, StringComparison.Ordinal));
        Interface.Find<ComboBox>(dialog, static box => AutomationProperties.GetName(box) == table).SelectedIndex = 1;
        await Interface.UntilAsync(() => !DesignWindow.Texts(dialog).Contains(words, StringComparison.Ordinal));
        await DesignWindow.AcceptAsync(view, CreateIndex);
        await Assert.That(await DesignSource.ValueAsync(session, FullTextIndex.Search(item, "id", "rome"))).IsNull();
        await Assert.That(await DesignSource.ValueAsync(session, FullTextIndex.Search(item, "id", "oslo"))).IsNotNull();
    });

    /// <summary>Verifies that functions and triggers of a server are created from the suggested statements.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task TriggersOfServersAreCreated() => Interface.RunAsync(static async view =>
    {
        foreach (var adapter in Servers.All())
        {
            if (adapter is not "PostgreSQL")
            {
                continue;
            }

            await using var scope = await Servers.OpenAsync(adapter);
            var session = scope.Session;
            _ = await session.ExecuteAsync($"CREATE TABLE {session.Dialect.Relation(new(CatalogKind.Table, Customers, scope.Schema))}(id INTEGER PRIMARY KEY)", CancellationToken.None);
            await DesignWindow.AddAsync(view, session);
            var table = new CatalogItem(CatalogKind.Table, Customers, scope.Schema);
            await DesignWindow.RunAsync(view, "new-function", session, new(CatalogKind.Schema, scope.Schema!));
            var dialog = await DesignWindow.DialogAsync(view);
            Interface.Type(view, "touched");
            Interface.Find<ComboBox>(dialog, static box => AutomationProperties.GetName(box) == "Kind").SelectedIndex = TriggerFunction;
            await Assert.That(Field(dialog, "Statement").Text).Contains("RETURNS trigger");
            await DesignWindow.AcceptAsync(view, "Create function");
            await DesignWindow.RunAsync(view, "new-trigger", session, table);
            dialog = await DesignWindow.DialogAsync(view);
            Interface.Type(view, Touched);
            var function = $"{session.Dialect.Column(scope.Schema!)}.\"touched\"";
            await Interface.UntilAsync(() => Interface.Find<ComboBox>(dialog, static box => box.IsEditable).ItemCount != 0);
            await Assert.That(Interface.Find<ComboBox>(dialog, static box => box.IsEditable).Text).IsEqualTo(function);
            await DesignWindow.AcceptAsync(view, "Add trigger");
            await Assert.That((await session.DescribeAsync(table, CancellationToken.None)).Triggers[0].Name).IsEqualTo(Touched);
            await view.Shell.Pages.CloseAsync([.. view.Shell.Pages.Items]);
        }
    });

    /// <summary>Verifies that a trigger with statements is created from the form and runs.</summary>
    /// <param name="adapter">Adapter name.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [MethodDataSource(typeof(Servers), nameof(Servers.All))]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task TriggerStatementsRun(string adapter) => Interface.RunAsync(async view =>
    {
        if (adapter is Servers.PostgreSql)
        {
            // Its triggers run a function instead.
            return;
        }

        await using var scope = await Servers.OpenAsync(adapter);
        var session = await scope.AnotherAsync();
        _ = await session.ExecuteAsync("CREATE TABLE customers (id INTEGER PRIMARY KEY); CREATE TABLE notes (message VARCHAR(20))", CancellationToken.None);
        await DesignWindow.AddAsync(view, session);
        var table = new CatalogItem(CatalogKind.Table, Customers, scope.Schema);
        await DesignWindow.RunAsync(view, "new-trigger", session, table);
        var dialog = await DesignWindow.DialogAsync(view);
        Interface.Type(view, Touched);
        Field(dialog, "Statements").Text = "INSERT INTO notes (message) VALUES ('it''s new')";
        await DesignWindow.AcceptAsync(view, "Add trigger");
        await Assert.That((await session.DescribeAsync(table, CancellationToken.None)).Triggers[0].Name).IsEqualTo(Touched);
        _ = await session.ExecuteAsync("INSERT INTO customers VALUES (1)", CancellationToken.None);
        await Assert.That(await SessionReader.TextAsync(session, "SELECT message FROM notes")).IsEqualTo("it's new");
    });

    /// <summary>Creates an entry of the main schema.</summary>
    /// <param name="kind">Kind of entry.</param>
    /// <param name="name">Entry name.</param>
    /// <returns>The entry.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static CatalogItem Item(CatalogKind kind, string name) => new(kind, name, DesignWindow.Schema);

    /// <summary>Gives the selected entry of the explorer another name.</summary>
    /// <param name="view">Main view.</param>
    /// <param name="session">Source.</param>
    /// <param name="name">New name.</param>
    /// <returns>Completion when everything shows the name.</returns>
    private static async Task RenameAsync(MainView view, IDataSession session, string name)
    {
        await DesignWindow.RunAsync(view, CommandIds.Rename, session, view.Shell.Explorer.Selected!.Item!);
        _ = await DesignWindow.DialogAsync(view);
        Interface.Type(view, name);
        await DesignWindow.AcceptAsync(view, "Rename");
        await Interface.ReportsAsync(view.Shell.Work, $" to {name}.");
        await Interface.UntilAsync(() => view.Shell.Pages.Current?.Item?.Name == name);
    }

    /// <summary>Finds an entry of the explorer.</summary>
    /// <param name="view">Main view.</param>
    /// <param name="name">Shown name.</param>
    /// <returns>The entry, or null while it is not listed.</returns>
    private static ExplorerNode? Find(MainView view, string name)
    {
        foreach (var node in view.Shell.Explorer.Nodes)
        {
            if (node.Name == name)
            {
                return node;
            }
        }

        return null;
    }

    /// <summary>Finds a text field of a dialog.</summary>
    /// <param name="dialog">Dialog.</param>
    /// <param name="name">Accessible name.</param>
    /// <returns>The field.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static TextBox Field(DialogLayer dialog, string name) => Interface.Find<TextBox>(dialog, box => AutomationProperties.GetName(box) == name);
}
