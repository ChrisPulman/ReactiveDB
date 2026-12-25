// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Tests.Data.Schema;

/// <summary>Checks the catalog of a MariaDB server when one is configured.</summary>
public sealed class MySqlCatalogTests
{
    /// <summary>Stands for the unique name of the databases.</summary>
    private const string Placeholder = "NAME";

    /// <summary>Table whose name exists in both databases.</summary>
    private const string Customers = "customers";

    /// <summary>Results requested from a search.</summary>
    private const int SearchLimit = 20;

    /// <summary>Script with computed columns, prefix and text indexes, cyclic references between databases, a broken view, a sequence and odd names.</summary>
    private const string Setup = """
        CREATE TABLE customers (
          id int unsigned NOT NULL AUTO_INCREMENT PRIMARY KEY,
          code varchar(20) NOT NULL DEFAULT 'none' COMMENT 'Short ''code''',
          price decimal(10,2) DEFAULT NULL CHECK (price > 0),
          total decimal(12,2) GENERATED ALWAYS AS (price * 2) STORED,
          virt int AS (id + 1) VIRTUAL,
          mood enum('good','it''s bad') DEFAULT 'good',
          created datetime(6) NOT NULL DEFAULT current_timestamp(6) ON UPDATE current_timestamp(6),
          tok char(36) DEFAULT (uuid()),
          bits bit(4) DEFAULT b'101', num int DEFAULT 5, body text, fav int, empt varchar(5) DEFAULT '',
          CONSTRAINT code_key UNIQUE (code), CONSTRAINT odd CHECK (code <> '' and price < 1000), KEY ix_desc (price, code(5)), FULLTEXT KEY ft (body)
        ) COMMENT='Everyone who''s bought' AUTO_INCREMENT=100;
        CREATE TABLE orders (customer_id int unsigned NOT NULL, line smallint NOT NULL, note text, PRIMARY KEY (customer_id, line),
          CONSTRAINT orders_customer FOREIGN KEY (customer_id) REFERENCES customers (id) ON DELETE CASCADE ON UPDATE CASCADE);
        ALTER TABLE customers ADD CONSTRAINT cyc FOREIGN KEY (id) REFERENCES orders (customer_id);
        CREATE TABLE `NAME 2`.`My ``t"x` (`a b` int PRIMARY KEY, `q'r` int, other int unsigned, UNIQUE (`q'r`),
          CONSTRAINT far FOREIGN KEY (other) REFERENCES NAME.customers(id));
        CREATE TABLE `NAME 2`.customers (id int);
        CREATE VIEW v AS SELECT id, concat(code, 'x') AS c FROM customers;
        CREATE VIEW `NAME 2`.w AS SELECT * FROM NAME.v;
        CREATE TABLE gone (x int); CREATE VIEW broken AS SELECT x FROM gone; DROP TABLE gone;
        CREATE SEQUENCE sq START WITH 5 INCREMENT BY 2;
        CREATE TABLE usesseq (id int DEFAULT nextval(NAME.sq));
        CREATE FUNCTION twice(x int, y int) RETURNS int DETERMINISTIC RETURN x * 2 + y;
        CREATE PROCEDURE go(IN a int, OUT b int) BEGIN SELECT a INTO b; SELECT 1; END;
        CREATE TRIGGER t1 BEFORE INSERT ON customers FOR EACH ROW BEGIN SET NEW.num = 1; END;
        """;

    /// <summary>Entries of the first database.</summary>
    private const string ExpectedTree = """
        customers
        Column id | int(10) unsigned [Required, PrimaryKey, ForeignKey]
        Column code | varchar(20) [Required, Unique]
        Column price | decimal(10,2)
        Column total | decimal(12,2)
        Column virt | int(11)
        Column mood | enum('good','it''s bad')
        Column created | datetime(6) [Required]
        Column tok | char(36)
        Column bits | bit(4)
        Column num | int(11)
        Column body | text
        Column fav | int(11)
        Column empt | varchar(5)
        Folder Keys and checks | 4
          Key Primary key | id
          Key code_key | Unique: code
          Check odd | `code` <> '' and `price` < 1000
          Check `price` > 0 | Check
        Folder Foreign keys | 1
          ForeignKey cyc | id → orders (customer_id)
        Folder Indexes | 2
          Index ft | body
          Index ix_desc | price, code
        Folder Triggers | 1
          Trigger t1 | Before insert
        orders
        Column customer_id | int(10) unsigned [Required, PrimaryKey, ForeignKey]
        Column line | smallint(6) [Required, PrimaryKey]
        Column note | text
        Folder Keys and checks | 1
          Key Primary key | customer_id, line
        Folder Foreign keys | 1
          ForeignKey orders_customer | customer_id → customers (id)
        usesseq
        Column id | int(11)
        broken
        v
        Column id | int(10) unsigned
        Column c | varchar(21)
        Sequences
        Sequence sq
        Functions
        Routine go | Procedure
        Routine twice | returns int(11)
        """;

    /// <summary>Entries of the second database.</summary>
    private const string ExpectedOtherTree = """
        customers
        Column id | int(11)
        My `t"x
        Column a b | int(11) [Required, PrimaryKey]
        Column q'r | int(11) [Unique]
        Column other | int(10) unsigned [ForeignKey]
        Folder Keys and checks | 2
          Key Primary key | a b
          Key q'r | Unique: q'r
        Folder Foreign keys | 1
          ForeignKey far | other → NAME.customers (id)
        Folder Indexes | 1
          Index far | other
        w
        Column id | int(10) unsigned
        Column c | varchar(21)
        """;

    /// <summary>Facts of every table and view of the first database.</summary>
    private const string ExpectedTables = """
        View NAME.broken
        Table NAME.customers rows 0 -- Everyone who's bought
          id: int(10) unsigned required identity
          code: varchar(20) required default 'none'
          price: decimal(10,2)
          total: decimal(12,2) computed `price` * 2
          virt: int(11) computed `id` + 1
          mood: enum('good','it''s bad') default 'good'
          created: datetime(6) required default current_timestamp(6)
          tok: char(36) default uuid()
          bits: bit(4) default b'101'
          num: int(11) default 5
          body: text
          fav: int(11)
          empt: varchar(5) default ''
          primary key (id)
          unique code_key(code)
          foreign key cyc(id) to NAME.orders(customer_id) on delete RESTRICT on update RESTRICT
          check odd(`code` <> '' and `price` < 1000)
          check (`price` > 0)
          index ft(body) using FULLTEXT
          index ix_desc(price + code)
          trigger t1 BEFORE INSERT
        Table NAME.orders rows 0
          customer_id: int(10) unsigned required
          line: smallint(6) required
          note: text
          primary key (customer_id, line)
          foreign key orders_customer(customer_id) to NAME.customers(id) on delete CASCADE on update CASCADE
        Table NAME.usesseq rows 0
          id: int(11) default nextval(`NAME`.`sq`)
        View NAME.v
          id: int(10) unsigned
          c: varchar(21)
        """;

    /// <summary>The explorer lists databases as schemas, with tables, views, folders and column badges.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ListsEverything()
    {
        await using var server = await CatalogServer.OpenMySqlAsync(Setup);
        if (server is null)
        {
            return;
        }

        var catalog = server.Session.Catalog;
        var schemas = CatalogText.Items(await CatalogText.ChildrenAsync(catalog, null));
        await Assert.That(schemas).Contains($"Schema {server.Name} 2.{server.Name} 2");
        await Assert.That(schemas).DoesNotContain("information_schema");
        await Assert.That(await TreeAsync(server, server.Name)).IsEqualTo(ExpectedTree);
        await Assert.That(await TreeAsync(server, $"{server.Name} 2")).IsEqualTo(ExpectedOtherTree);
        await Assert.That(Array.Find(await CatalogText.ChildrenAsync(catalog, Schema(server.Name)), static item => item.Name == Customers)!.IsEstimate).IsTrue();
        var broken = new CatalogItem(CatalogKind.View, "broken", server.Name);
        await Assert.That(async () => await CatalogText.ChildrenAsync(catalog, broken)).Throws<InvalidOperationException>();
    }

    /// <summary>One table and the whole database have the same facts, and one table has the statement of the server.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DescribesTables()
    {
        await using var server = await CatalogServer.OpenMySqlAsync(Setup);
        if (server is null)
        {
            return;
        }

        var tables = await server.Session.Catalog.DatabaseModelAsync(Schema(server.Name), null, CancellationToken.None);
        await Assert.That(CatalogText.Describe(tables).Replace(server.Name, Placeholder, StringComparison.Ordinal)).IsEqualTo(ExpectedTables);
        foreach (var table in tables)
        {
            await Assert.That(CatalogText.Describe(await server.Session.DescribeAsync(table.Item, CancellationToken.None))).IsEqualTo(CatalogText.Describe(table));
        }

        var orders = await server.Session.DescribeAsync(new(CatalogKind.Table, "orders", server.Name), CancellationToken.None);
        await Assert.That(orders.Definition).StartsWith($"CREATE TABLE `{server.Name}`.`orders` (\n  `customer_id` int(10) unsigned NOT NULL,");
        await Assert.That(orders.Definition).EndsWith(";");
    }

    /// <summary>Assembled definitions create the same tables again.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DefinitionsRunAgain()
    {
        await using var server = await CatalogServer.OpenMySqlAsync(Setup);
        if (server is null)
        {
            return;
        }

        var session = server.Session;
        var before = await session.Catalog.DatabaseModelAsync(Schema(server.Name), null, CancellationToken.None);
        foreach (var table in before)
        {
            if (table is { Columns.Count: 0 })
            {
                continue;
            }

            var kind = table.Item.Kind is CatalogKind.View ? "VIEW" : "TABLE";
            _ = await session.ExecuteAsync($"SET FOREIGN_KEY_CHECKS = 0; DROP {kind} {table.Item.Name}; {table.Definition}", CancellationToken.None);
        }

        var after = await session.Catalog.DatabaseModelAsync(Schema(server.Name), null, CancellationToken.None);

        // Dropping a table removes its trigger, and the server names the unnamed condition.
        var expected = CatalogText.Describe(before).Replace("\n  trigger t1 BEFORE INSERT", string.Empty, StringComparison.Ordinal);
        await Assert.That(CatalogText.Describe(after).Replace("CONSTRAINT_1", string.Empty, StringComparison.Ordinal).Split('\n').Order()).IsEquivalentTo(expected.Split('\n').Order());
    }

    /// <summary>A search finds tables before columns, and views, foreign keys and defaults are found before a change.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SearchesAndFindsDependents()
    {
        await using var server = await CatalogServer.OpenMySqlAsync(Setup);
        if (server is null)
        {
            return;
        }

        var found = CatalogText.Items(await server.Session.Catalog.SearchAsync($"{server.Name}.CUST", SearchLimit, CancellationToken.None));
        await Assert.That(found.Replace(server.Name, Placeholder, StringComparison.Ordinal)).IsEqualTo("Table NAME.customers\nTable NAME 2.customers");
        await Assert.That(await DependentsAsync(server, new(CatalogKind.Table, Customers, server.Name))).IsEqualTo("""
            ForeignKey: Table NAME.orders | orders_customer
            ForeignKey: Table NAME 2.My `t"x | far
            View: View NAME.v
            """);
        await Assert.That(await DependentsAsync(server, new(CatalogKind.Column, "price", server.Name) { Owner = Customers })).IsEqualTo("""
            Check: Check NAME.customers.odd | `code` <> '' and `price` < 1000
            Check: Check NAME.customers.`price` > 0 | Check
            Index: Index NAME.customers.ix_desc | price, code
            Computed: Column NAME.customers.total | decimal(12,2)
            """);
        await Assert.That(await DependentsAsync(server, new(CatalogKind.Sequence, "sq", server.Name))).IsEqualTo("Default: Column NAME.usesseq.id | nextval(`NAME`.`sq`)");
    }

    /// <summary>Sequences and functions have details and their original statements.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DescribesPrograms()
    {
        await using var server = await CatalogServer.OpenMySqlAsync(Setup);
        if (server is null)
        {
            return;
        }

        var catalog = server.Session.Catalog;
        var sequence = await catalog.SequenceAsync(new(CatalogKind.Sequence, "sq", server.Name), CancellationToken.None);
        await Assert.That($"{sequence.Start} {sequence.Increment} {sequence.Current}").IsEqualTo("5 2 ");
        await Assert.That(sequence.Definition).StartsWith($"CREATE SEQUENCE `{server.Name}`.`sq` start with 5");
        var procedure = await catalog.RoutineAsync(new(CatalogKind.Routine, "go", server.Name) { Subtype = "PROCEDURE" }, CancellationToken.None);
        await Assert.That(procedure.Item.Subtype).IsEqualTo("PROCEDURE");
        await Assert.That(procedure.Parameters[1]).IsEqualTo(new("b", "int(11)", "OUT"));
        await Assert.That(procedure.Definition).Contains($"PROCEDURE `{server.Name}`.`go`(IN a int, OUT b int)");
        await Assert.That((await catalog.RoutineAsync(new(CatalogKind.Routine, "twice", server.Name), CancellationToken.None)).Returns).IsEqualTo("int(11)");
    }

    /// <summary>Creates the entry of a database.</summary>
    /// <param name="name">Database name.</param>
    /// <returns>A schema entry.</returns>
    private static CatalogItem Schema(string name) => new(CatalogKind.Schema, name, name);

    /// <summary>Lists everything below a database.</summary>
    /// <param name="server">Server.</param>
    /// <param name="name">Database name.</param>
    /// <returns>The tree with a constant database name.</returns>
    private static async Task<string> TreeAsync(CatalogServer server, string name)
    {
        var text = new System.Text.StringBuilder();
        foreach (var item in await CatalogText.ChildrenAsync(server.Session.Catalog, Schema(name)))
        {
            _ = text.Append(item.Name).Append('\n');
            _ = item.Name is "broken" ? text : text.Append(await CatalogText.TreeAsync(server.Session.Catalog, item)).Append('\n');
        }

        return text.ToString().TrimEnd('\n').Replace(server.Name, Placeholder, StringComparison.Ordinal);
    }

    /// <summary>Finds dependencies.</summary>
    /// <param name="server">Server.</param>
    /// <param name="item">Table, sequence or column.</param>
    /// <returns>The dependencies with a constant database name.</returns>
    private static async Task<string> DependentsAsync(CatalogServer server, CatalogItem item) =>
        CatalogText.Dependents(await server.Session.Catalog.DependentsAsync(item, CancellationToken.None)).Replace(server.Name, Placeholder, StringComparison.Ordinal);
}
