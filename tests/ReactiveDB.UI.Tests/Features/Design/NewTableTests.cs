// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.State;
using ReactiveDB.UI.State.Design;
using ReactiveDB.UI.Tests.State.Design;
using ReactiveDB.UI.Tests.Views;

namespace ReactiveDB.UI.Tests.Features.Design;

/// <summary>Tests how tables are created with real key presses.</summary>
public sealed class NewTableTests
{
    /// <summary>Text of the button that creates a table.</summary>
    private const string Create = "Create table";

    /// <summary>Name of a table that the tests create.</summary>
    private const string Visits = "visits";

    /// <summary>Name of the table that is copied.</summary>
    private const string People = "people";

    /// <summary>Name of a copy.</summary>
    private const string Guests = "guests";

    /// <summary>Table that is copied.</summary>
    private const string Script = """
        CREATE SEQUENCE people_id_seq;
        CREATE TABLE people(id INTEGER DEFAULT nextval('people_id_seq') PRIMARY KEY, name VARCHAR NOT NULL, age INTEGER CHECK (age > 0));
        CREATE INDEX people_name_idx ON people(name);
        CREATE TABLE visits(id INTEGER);
        INSERT INTO people (name, age) VALUES ('Ann', 30), ('Bo', 40);
        """;

    /// <summary>Verifies that a table with numbered rows can be created with the keyboard only.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task TablesAreCreatedWithTheKeyboard() => Interface.RunAsync(static async view =>
    {
        var session = await DesignWindow.OpenAsync(view, string.Empty);
        Interface.Press(view, PhysicalKey.T, RawInputModifiers.Control | RawInputModifiers.Shift);
        var designer = await DesignWindow.DesignerAsync(view);
        await Assert.That(DesignWindow.Focused(view)).IsEqualTo("Table name");
        Interface.Press(view, PhysicalKey.S, RawInputModifiers.Control);
        await Assert.That(DesignWindow.Texts(designer)).Contains("Enter a name for the table.");
        Interface.Type(view, Visits);
        Interface.Press(view, PhysicalKey.Enter);
        await Assert.That(DesignWindow.Focused(view)).IsEqualTo("Name of column 2");
        Interface.Type(view, "visited_at");
        Interface.Press(view, PhysicalKey.Enter);
        Interface.Type(view, "note");
        await Assert.That(view.Shell.Pages.Current!.Title.Value).IsEqualTo(new(Visits, "memory", true));
        Interface.Press(view, PhysicalKey.S, RawInputModifiers.Control);
        _ = await DesignWindow.DialogAsync(view);
        await DesignWindow.AcceptAsync(view, Create);
        await Interface.UntilAsync(() => view.Shell.Pages.Current is { Item.Name: Visits });
        await Assert.That(view.Shell.Pages.Items).Count().IsEqualTo(1);
        _ = await session.ExecuteAsync("INSERT INTO visits (note) VALUES ('first'), ('second')", CancellationToken.None);
        await Assert.That(await DesignSource.ValueAsync(session, "SELECT MAX(id) FROM visits")).IsEqualTo("2");
        var table = await DesignWindow.DescribeAsync(session, Visits);
        await Assert.That((table.Columns[0].Type, table.Columns[1].Type, table.Columns[^1].Type)).IsEqualTo(("INTEGER", "TIMESTAMP", "VARCHAR"));
    });

    /// <summary>Verifies that names typed while the statements are written are part of the new table.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ChangesDuringTheCheckAreCreated() => Interface.RunAsync(static async view =>
    {
        var session = await DesignWindow.OpenHeldAsync(view, string.Empty);
        await DesignWindow.RunAsync(view, "new-table", session, null);
        _ = await DesignWindow.DesignerAsync(view);
        Interface.Type(view, Visits);
        Interface.Press(view, PhysicalKey.Enter);
        Interface.Type(view, "place");
        var checking = session.Hold(nameof(ISchemaCatalog.BrowseAsync));
        Interface.Press(view, PhysicalKey.S, RawInputModifiers.Control);
        await Interface.UntilAsync(() => checking.IsReached);
        Interface.Press(view, PhysicalKey.Enter);
        Interface.Type(view, "note");
        checking.Open();
        _ = await DesignWindow.DialogAsync(view);
        await DesignWindow.AcceptAsync(view, Create);
        await Interface.UntilAsync(() => view.Shell.Pages.Current is { Item.Name: Visits });
        await Assert.That(DesignWindow.Columns(await DesignWindow.DescribeAsync(session, Visits))).IsEqualTo("id, place, note");
    });

    /// <summary>Verifies that names and types can have several words, although a space at the end does not belong to them.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task WordsAreTypedWithSpaces() => Interface.RunAsync(static async view =>
    {
        _ = await DesignWindow.OpenAsync(view, string.Empty);
        Interface.Press(view, PhysicalKey.T, RawInputModifiers.Control | RawInputModifiers.Shift);
        var designer = await DesignWindow.DesignerAsync(view);
        Interface.Type(view, Visits);
        Interface.Press(view, PhysicalKey.Enter);
        foreach (var part in (string[])["length", " ", "of", " ", "stay", " "])
        {
            Interface.Type(view, part);
        }

        Interface.Press(view, PhysicalKey.Tab);
        Interface.Press(view, PhysicalKey.A, RawInputModifiers.Control);
        foreach (var part in (string[])["DOUBLE", " ", "PRECISION"])
        {
            Interface.Type(view, part);
        }

        var column = designer.Design.Current.Columns[1];
        await Assert.That((column.Name, column.Type)).IsEqualTo(("length of stay", "DOUBLE PRECISION"));
    });

    /// <summary>Verifies that a table can be created like another one, with new numbers for the copied rows.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task TablesAreCopied() => Interface.RunAsync(static async view =>
    {
        var session = await DesignWindow.OpenAsync(view, Script);
        await DesignWindow.RunAsync(view, "new-table-like", session, new(CatalogKind.Table, People, DesignWindow.Schema));
        var designer = await DesignWindow.DesignerAsync(view);
        Interface.Type(view, Guests);
        designer.Design.Edit(null, table => DesignEdits.Rename(table, 1, "full_name", designer.Design.Dialect));
        var page = view.Shell.Pages.Current!.View;

        // The shortcuts of the page also work beside the list of columns.
        var copy = Interface.Find<CheckBox>(page, static box => box.Content is "Also copy 2 rows from people");
        Interface.Focus(copy);
        Interface.Press(view, PhysicalKey.Space);
        await Assert.That(copy.IsChecked).IsTrue();
        Interface.Press(view, PhysicalKey.S, RawInputModifiers.Control);
        var dialog = await DesignWindow.DialogAsync(view);
        await Assert.That(DesignWindow.Texts(dialog)).Contains("Copy the rows of people");
        await DesignWindow.AcceptAsync(view, Create);
        await Interface.UntilAsync(() => view.Shell.Pages.Current is { Item.Name: Guests });
        await Assert.That(await DesignSource.ValueAsync(session, "SELECT MAX(id) || ' ' || MAX(full_name) FROM guests")).IsEqualTo("2 Bo");
        var table = await DesignWindow.DescribeAsync(session, Guests);
        await Assert.That((table.Checks.Count, table.Indexes[0].Name)).IsEqualTo((1, "guests_name_idx"));
    });

    /// <summary>Verifies that the rows of a query become a table, and that other statements are refused.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task QueriesBecomeTables() => Interface.RunAsync(static async view =>
    {
        var session = await DesignWindow.OpenAsync(view, Script);
        await DesignWindow.RunAsync(view, "new-table-query", session, new(CatalogKind.Table, People, DesignWindow.Schema));
        var dialog = await DesignWindow.DialogAsync(view);
        Interface.Type(view, "adults");
        var query = Interface.Find<TextBox>(dialog, static box => AutomationProperties.GetName(box) == "Query");
        await Assert.That(query.Text).IsEqualTo("SELECT * FROM main.people");
        query.Text = "DELETE FROM people";
        Interface.Click(dialog, Create);
        await Interface.UntilAsync(() => DesignWindow.Texts(dialog).Contains("Enter one query, such as", StringComparison.Ordinal));
        query.Text = "SELECT name, age FROM people WHERE age > 30";
        await DesignWindow.AcceptAsync(view, Create);
        await Interface.UntilAsync(() => view.Shell.Pages.Current is { Item.Name: "adults" });
        await Assert.That(await DesignSource.ValueAsync(session, "SELECT MAX(name) FROM adults")).IsEqualTo("Bo");
        await Assert.That(view.Shell.Work.Latest.Value).IsEqualTo(new("Created adults.", false));
    });

    /// <summary>Verifies that closing a page asks before it discards a design.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task DiscardingAsks() => Interface.RunAsync(static async view =>
    {
        var session = await DesignWindow.OpenAsync(view, string.Empty);
        await DesignWindow.RunAsync(view, "new-table", session, null);
        _ = await DesignWindow.DesignerAsync(view);
        Interface.Type(view, Visits);
        Interface.Press(view, PhysicalKey.W, RawInputModifiers.Control);
        _ = await DesignWindow.DialogAsync(view);
        Interface.Press(view, PhysicalKey.Escape);
        await Interface.UntilAsync(() => !view.Shell.Dialogs.IsOpen);
        await Assert.That(view.Shell.Pages.Items).Count().IsEqualTo(1);
        Interface.Press(view, PhysicalKey.W, RawInputModifiers.Control);
        _ = await DesignWindow.DialogAsync(view);
        await DesignWindow.AcceptAsync(view, "Discard table");
        await Interface.UntilAsync(() => view.Shell.Pages.Items.Count == 0);
    });

    /// <summary>Verifies that every size and theme shows the whole page.</summary>
    /// <param name="width">Window width.</param>
    /// <param name="height">Window height.</param>
    /// <param name="theme">Theme.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [Arguments(640, 420, "Dark")]
    [Arguments(1024, 700, "Light")]
    [Arguments(1280, 860, "Dark")]
    [Arguments(1920, 1080, "Light")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task EverythingFits(int width, int height, string theme) => Interface.RunAsync(
        settings => settings with { Theme = Enum.Parse<ThemeChoice>(theme) },
        async (application, view) =>
        {
            await Assert.That(application.Settings).IsNotNull();
            Interface.Resize(view, width, height);
            var session = await DesignWindow.OpenAsync(view, $"{Script};CREATE SCHEMA other;");
            await DesignWindow.RunAsync(view, "new-table-like", session, new(CatalogKind.Table, People, DesignWindow.Schema));
            var designer = await DesignWindow.DesignerAsync(view);
            Interface.Type(view, Guests);
            await Assert.That(designer.Design.Current.Item.Name).IsEqualTo(Guests);
            await Assert.That(string.Join('\n', LayoutCheck.Problems(view.Shell.Pages.Current!.View))).IsEmpty();
        });
}
