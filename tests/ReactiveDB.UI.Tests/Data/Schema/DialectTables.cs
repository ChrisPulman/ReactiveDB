// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Tests.Data.Schema;

/// <summary>Tables that refer to each other, as they are before a change.</summary>
internal static class DialectTables
{
    /// <summary>Table that most changes are made to.</summary>
    internal const string Orders = "orders";

    /// <summary>Table that orders refer to.</summary>
    internal const string Customers = "customers";

    /// <summary>Table that refers to orders.</summary>
    internal const string Lines = "lines";

    /// <summary>Table that refers to itself.</summary>
    internal const string Parts = "parts";

    /// <summary>Table with a numbered key and a computed column, where the source has them.</summary>
    internal const string Tickets = "tickets";

    /// <summary>Key column.</summary>
    internal const string Id = "id";

    /// <summary>Name column.</summary>
    internal const string Name = "name";

    /// <summary>Unique text column.</summary>
    internal const string Code = "code";

    /// <summary>Indexed text column.</summary>
    internal const string Label = "label";

    /// <summary>Column with a default and a check.</summary>
    internal const string Quantity = "quantity";

    /// <summary>Column of decimal values.</summary>
    internal const string Price = "price";

    /// <summary>Column without any constraint.</summary>
    internal const string Note = "note";

    /// <summary>Reference to another part.</summary>
    internal const string Parent = "parent_id";

    /// <summary>Column that a computed column uses.</summary>
    internal const string Size = "size";

    /// <summary>Computed column.</summary>
    internal const string Total = "total";

    /// <summary>Length of short text.</summary>
    internal const int Short = 20;

    /// <summary>Reference to customers.</summary>
    private const string Customer = "customer_id";

    /// <summary>Reference to orders.</summary>
    private const string Order = "order_id";

    /// <summary>Creates the definitions, referenced tables first.</summary>
    /// <param name="source">Source.</param>
    /// <returns>The definitions.</returns>
    internal static IReadOnlyList<TableModel> Create(DialectSource source) =>
    [
        new(source.Table(Customers), [new(Id, source.Integer, true), new(Name, source.TextOf(Short))], [new("pk_customers", true, [Id])], [], [], []),
        new(
            source.Table(Parts),
            [new(Id, source.Integer, true), new(Name, source.TextOf(Short), true), new(Parent, source.Integer)],
            [new("pk_parts", true, [Id])],
            [new("fk_parts_parent", [Parent], source.Table(Parts), [Id])],
            [],
            []),
        new(
            source.Table(Orders),
            [
                new(Id, source.Integer, true),
                new(Code, source.TextOf(Short), true),
                new(Label, source.TextOf(Short)),
                new(Quantity, source.Integer, false, "1"),
                new(Price, source.Price),
                new(Note, source.TextOf(Short)),
                new(Customer, source.Integer),
            ],
            [new("pk_orders", true, [Id]), new("uq_orders_code", false, [Code])],
            [new("fk_orders_customers", [Customer], source.Table(Customers), [Id])],
            [new("ck_orders_quantity", "quantity >= 0")],
            [new("ix_orders_label", false, [Label])]),
        new(
            source.Table(Lines),
            [new(Id, source.Integer, true), new(Order, source.Integer, true), new(Label, source.TextOf(Short))],
            [new("pk_lines", true, [Id])],
            [new("fk_lines_orders", [Order], source.Table(Orders), [Id])],
            [],
            [new("ix_lines_order", false, [Order])]),
        new(
            source.Table(Tickets),
            [
                new(Id, source.Integer, true, IsIdentity: source.Has(DialectFeatures.Identity)),
                new(Name, source.TextOf(Short)),
                new(Size, source.Integer),
                new(Total, source.Integer, Computed: source.Has(DialectFeatures.ComputedColumns) ? "size * 2" : null),
            ],
            [new("pk_tickets", true, [Id])],
            [],
            [],
            []),
    ];

    /// <summary>Finds a definition.</summary>
    /// <param name="source">Source.</param>
    /// <param name="name">Table name.</param>
    /// <returns>The definition.</returns>
    internal static TableModel Find(DialectSource source, string name) => ((List<TableModel>)[.. Create(source)]).Find(table => table.Item.Name == name)!;

    /// <summary>Writes the rows that must survive every change.</summary>
    /// <param name="source">Source.</param>
    /// <returns>INSERT statements.</returns>
    internal static string Rows(DialectSource source)
    {
        var orders = source.Dialect.Relation(source.Table(Orders));
        var tickets = source.Dialect.Relation(source.Table(Tickets));
        var isStrict = ReferenceEquals(source.Dialect, SqlDialects.SqlServer);
        return $"""
            INSERT INTO {source.Dialect.Relation(source.Table(Customers))} (id, name) VALUES (1, 'Ann'), (2, 'Bob');
            INSERT INTO {source.Dialect.Relation(source.Table(Parts))} (id, name, parent_id) VALUES (1, 'case', NULL), (2, 'lid', 1);
            INSERT INTO {orders} (id, code, label, quantity, price, note, customer_id) VALUES (1, 'A-1', 'first', 1, 1.50, 'x', 1);
            INSERT INTO {orders} (id, code, label, quantity, price, note, customer_id) VALUES (2, 'A-2', 'second', 2, 2.50, NULL, 2);
            INSERT INTO {source.Dialect.Relation(source.Table(Lines))} (id, order_id, label) VALUES (1, 1, 'red'), (2, 2, 'blue');
            {(isStrict ? $"SET IDENTITY_INSERT {tickets} ON;" : string.Empty)}
            INSERT INTO {tickets} (id, name, size) VALUES (1, 'one', 1), (5, 'two', 2);
            {(isStrict ? $"SET IDENTITY_INSERT {tickets} OFF;" : string.Empty)}
            """;
    }

    /// <summary>Lists the inserted values of the column that must survive.</summary>
    /// <param name="change">Change.</param>
    /// <returns>The sorted values.</returns>
    internal static string Values(DialectCase change) => change.Table switch
    {
        Customers => "Ann,Bob",
        Parts => "case,lid",
        Tickets => "one,two",
        Lines => "blue,red",
        _ => change.Keeps is Label or "title" ? "first,second" : "A-1,A-2",
    };
}
