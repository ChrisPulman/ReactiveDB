// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.Tests.Views;
using ReactiveDB.UI.Views;
using ReactiveDB.UI.Views.Design;

namespace ReactiveDB.UI.Tests.Features.Design;

/// <summary>Tests the definition of tables and the pages of other entries.</summary>
public sealed class ObjectPageTests
{
    /// <summary>Name of the table.</summary>
    private const string People = "people";

    /// <summary>Name of the index.</summary>
    private const string Index = "people_name_idx";

    /// <summary>Name of the sequence.</summary>
    private const string Tickets = "tickets";

    /// <summary>Entries of the tests.</summary>
    private const string Script = """
        CREATE TABLE people(id INTEGER PRIMARY KEY, name VARCHAR, street VARCHAR, city VARCHAR, country VARCHAR, telephone VARCHAR, email VARCHAR);
        CREATE TABLE visits(id INTEGER DEFAULT nextval('tickets'));
        CREATE INDEX people_name_idx ON people(name);
        CREATE VIEW names AS SELECT name FROM people;
        CREATE MACRO twice(x) AS x * 2;
        """;

    /// <summary>Verifies that tables and views show their statements, which can be opened in the editor.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task DefinitionsAreShown() => Interface.RunAsync(static async view =>
    {
        var session = await OpenAsync(view);
        var opened = string.Empty;
        view.Shell.OpenEditor = (_, sql, _) => opened = sql;
        var page = view.Shell.OpenTable(session, Item(CatalogKind.Table, People), SectionIds.Definition)!;
        await Interface.UntilAsync(() => Definition(page.View) is { Text.Length: > 0 });
        await Assert.That(Definition(page.View)!.Text).Contains("CREATE INDEX people_name_idx ON people (name)");
        await Assert.That(DesignWindow.Focused(view)).IsEqualTo("Definition");
        Interface.Click(page.View, "Open in editor");
        await Assert.That(opened).StartsWith("CREATE TABLE people");
        await Assert.That(opened).Contains("\n    street VARCHAR");
        page = view.Shell.OpenTable(session, Item(CatalogKind.View, "names"), SectionIds.Definition)!;
        await Interface.UntilAsync(() => Definition(page.View) is { Text.Length: > 0 });
        Interface.Click(page.View, "Change query…");
        _ = await DesignWindow.DialogAsync(view);
        await Assert.That(string.Join('\n', LayoutCheck.Problems(page.View))).IsEmpty();
    });

    /// <summary>Verifies that a function page asks for the parameters and shows the result.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task FunctionsAreRun() => Interface.RunAsync(static async view =>
    {
        var session = await OpenAsync(view);
        await view.Shell.OpenAsync(session, Item(CatalogKind.Routine, "twice"));
        var page = await PageAsync(view);
        await Assert.That(DesignWindow.Texts(page)).Contains("Parameters");
        Interface.Click(page, "Run…");
        _ = await DesignWindow.DialogAsync(view);
        Interface.Type(view, "21");
        await Interface.SubmitAsync(view.Shell.Dialogs);
        await Interface.UntilAsync(() => !view.Shell.Dialogs.IsOpen && DesignWindow.Texts(page).Contains("1 row.", StringComparison.Ordinal));
        await Assert.That(CellText.Format(Interface.Find<ResultGrid>(page).Source!.Row(0)![0])).IsEqualTo("42");
        await Assert.That(string.Join('\n', LayoutCheck.Problems(page))).IsEmpty();
    });

    /// <summary>Verifies that the page of an index follows a new name and closes with the index.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task PagesFollowTheirEntries() => Interface.RunAsync(static async view =>
    {
        const string renamed = "people_idx";
        var session = await OpenAsync(view);
        await view.Shell.OpenAsync(session, Item(CatalogKind.Index, Index) with { Owner = People });
        var page = await PageAsync(view);
        Interface.Click(page, "Rename…");
        _ = await DesignWindow.DialogAsync(view);
        Interface.Type(view, renamed);
        await DesignWindow.AcceptAsync(view, "Rename");
        await Interface.UntilAsync(() => view.Shell.Pages.Current is { Item.Name: renamed });
        page = await PageAsync(view);
        await Assert.That(view.Shell.Pages.Items).Count().IsEqualTo(1);
        Interface.Click(page, "Delete…");
        _ = await DesignWindow.DialogAsync(view);
        await DesignWindow.AcceptAsync(view, "Delete index");
        await Interface.UntilAsync(() => view.Shell.Pages.Items.Count == 0);
        await Assert.That((await DesignWindow.DescribeAsync(session, People)).Indexes).IsEmpty();
    });

    /// <summary>Verifies that a sequence shows its next value and the tables that use it, and that a removed one is explained.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task SequencesShowTheirUsers() => Interface.RunAsync(static async view =>
    {
        var session = await OpenAsync(view);
        await view.Shell.OpenAsync(session, Item(CatalogKind.Sequence, Tickets));
        var page = await PageAsync(view);
        await Assert.That(DesignWindow.Texts(page)).Contains("visits.id (default value)");
        _ = await session.ExecuteAsync("INSERT INTO visits VALUES (nextval('tickets'))", CancellationToken.None);
        Interface.Press(view, PhysicalKey.F5);
        await Interface.UntilAsync(() => Fact(page, "Next value: 2") is not null);
        _ = await session.ExecuteAsync("DROP TABLE visits; DROP SEQUENCE tickets", CancellationToken.None);
        Interface.Press(view, PhysicalKey.F5);
        await Interface.ReportsAsync(view.Shell.Work, $"'{Tickets}' no longer exists.");
        await Assert.That(Fact(page, "Next value: 2")).IsNotNull();

        // A page that opens now has nothing else to show.
        await Assert.That(await view.Shell.Pages.CloseAsync(view.Shell.Pages.Current!)).IsTrue();
        await view.Shell.OpenAsync(session, Item(CatalogKind.Sequence, Tickets));
        await Interface.UntilAsync(() => view.Shell.Pages.Current is { } current && DesignWindow.Texts(current.View).Contains("Try again", StringComparison.Ordinal));
    });

    /// <summary>Opens the entries of the tests.</summary>
    /// <param name="view">Window content.</param>
    /// <returns>The session.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static Task<NativeSession> OpenAsync(MainView view) => DesignWindow.OpenAsync(view, $"CREATE SEQUENCE tickets;\n{Script}");

    /// <summary>Waits for the page of an entry.</summary>
    /// <param name="view">Window content.</param>
    /// <returns>The view of the page.</returns>
    private static async Task<ObjectView> PageAsync(MainView view)
    {
        await Interface.UntilAsync(() => view.Shell.Pages.Current?.View.FindDescendantOfType<ObjectView>() is not null);
        return view.Shell.Pages.Current!.View.FindDescendantOfType<ObjectView>()!;
    }

    /// <summary>Finds the text with a definition.</summary>
    /// <param name="page">Page.</param>
    /// <returns>The text, or null while it is read.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static DefinitionView? Definition(Control page) => page.FindDescendantOfType<DefinitionView>();

    /// <summary>Finds a value of the page.</summary>
    /// <param name="page">Page.</param>
    /// <param name="name">Label and value.</param>
    /// <returns>The value, or null.</returns>
    private static SelectableTextBlock? Fact(Control page, string name)
    {
        foreach (var visual in page.GetVisualDescendants())
        {
            if (visual is SelectableTextBlock text && AutomationProperties.GetName(text) == name)
            {
                return text;
            }
        }

        return null;
    }

    /// <summary>Creates an entry of the main schema.</summary>
    /// <param name="kind">Kind of entry.</param>
    /// <param name="name">Entry name.</param>
    /// <returns>The entry.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static CatalogItem Item(CatalogKind kind, string name) => new(kind, name, DesignWindow.Schema);
}
