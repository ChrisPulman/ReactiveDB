// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Guides;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Features.Guides;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.Tests.Views;
using ReactiveDB.UI.Views.Guides;

namespace ReactiveDB.UI.Tests.Data.Guides;

/// <summary>Finds the tables that a user means on a server with several databases.</summary>
public sealed class GuideTablesTests
{
    /// <summary>Database that the user opened.</summary>
    private const string Home = "guides";

    /// <summary>Another database on the same server.</summary>
    private const string Other = "copies";

    /// <summary>Table with the references.</summary>
    private const string Orders = "orders";

    /// <summary>Table that the others refer to.</summary>
    private const string Customers = "customers";

    /// <summary>Column that refers to a customer.</summary>
    private const string Reference = "customer_id";

    /// <summary>Rows of the tables in the other database.</summary>
    private const long Many = 100;

    /// <summary>Gets the tables of a server. Those of the other database are first and larger.</summary>
    private static IReadOnlyList<TableModel> Tables { get; } =
    [
        Table(Other, Customers, Many, "id"),
        Table(Other, Orders, Many, "id", Reference),
        Table(Home, "big_orders", 0, "id", Reference),
        Table(Home, Customers, 1, "id"),
        Table(Home, Orders, 1, "id", Reference),
        Table(Other, "notes", Many, "id", Reference),
    ];

    /// <summary>A copy of the tables in another database is no suggestion, but a table that exists only there is one.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CopiesAreNoSuggestions()
    {
        var forward = RelationHints.Find(new([new(Orders, Orders, Home)]), Tables);
        await Assert.That(forward).HasSingleItem();
        await Assert.That(forward[0].Table.Schema).IsEqualTo(Home);
        var names = new List<string>();
        foreach (var hint in RelationHints.Find(new([new(Customers, Customers, Home)]), Tables))
        {
            names.Add($"{hint.Table.Schema}.{hint.Table.Name}");
        }

        await Assert.That(string.Join(' ', names)).IsEqualTo("guides.big_orders guides.orders copies.notes");
    }

    /// <summary>A chosen table is connected by its reference in either direction. Nothing is suggested for tables that have nothing in common, or that are connected already.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ChosenTablesAreConnectedByTheirKeys()
    {
        const string line = "order_id";
        TableModel[] tables = [Table(Home, Customers, 1, "id", "name"), Table(Home, Orders, 1, "id", Reference), Table(Home, "order_lines", 1, line, "sku"), Table(Home, "notes", 1, "id", "body")];
        var question = new Question([new(Customers, Customers, Home)]);
        await Assert.That(RelationHints.For(question, tables[1], tables)!.Detail).IsEqualTo("customers.id = orders.customer_id");
        await Assert.That(RelationHints.For(question, tables[2], tables)).IsNull();
        await Assert.That(RelationHints.For(question, tables[^1], tables)).IsNull();
        question = new([new(Orders, Orders, Home)]);
        await Assert.That(RelationHints.For(question, tables[0], tables)!.Detail).IsEqualTo("orders.customer_id = customers.id");
        await Assert.That(RelationHints.For(question, tables[2], tables)!.Detail).IsEqualTo("orders.id = order_lines.order_id");
    }

    /// <summary>A task starts with a table of the opened database.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TasksStartInTheOpenedDatabase()
    {
        await using var shop = await GuideShop.OpenAsync(GuideSources.Native);
        var field = new GuideForm(shop.Source, Tables, null).TableField(ColumnUse.Key);
        await Assert.That(((TableModel)field.Default!).Item.Schema).IsEqualTo(Home);
    }

    /// <summary>The table with exactly the searched name is the first one, and the name of its database can be searched too.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [NotInParallel]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ExactNamesAreFirst() => Interface.RunAsync(async _ =>
    {
        TableModel? chosen = null;
        var list = TableChooser.Create(static () => Tables, table => chosen = table);
        var window = new Window { Content = list };
        window.Show();
        list.FocusSearch();
        Interface.Type(window, Orders);
        await Assert.That(((TableModel)list.Selected!).Item.Name).IsEqualTo(Orders);
        list.Restart();
        Interface.Type(window, "guides cust");
        Interface.Press(window, Avalonia.Input.PhysicalKey.Enter);
        await Assert.That(chosen!.Item).IsEqualTo(new(CatalogKind.Table, Customers, Home));
        window.Close();
    });

    /// <summary>Describes a table.</summary>
    /// <param name="schema">Database.</param>
    /// <param name="name">Name.</param>
    /// <param name="rows">Number of rows.</param>
    /// <param name="columns">Names of its columns.</param>
    /// <returns>The definition.</returns>
    private static TableModel Table(string schema, string name, long rows, params string[] columns) =>
        new(new(CatalogKind.Table, name, schema), Array.ConvertAll(columns, static column => new ColumnModel(column, "INTEGER")), [], [], [], []) { Rows = rows };
}
