// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Tests.Data.Schema;

/// <summary>Checks the catalog of a SQL Server when one is configured.</summary>
public sealed class SqlServerServerCatalogTests
{
    /// <summary>First schema of the script.</summary>
    private const string App = "app";

    /// <summary>Second schema of the script.</summary>
    private const string Odd = "odd ]one";

    /// <summary>Table whose name exists in two schemas.</summary>
    private const string Customers = "customers";

    /// <summary>Results requested from a search.</summary>
    private const int SearchLimit = 20;

    /// <summary>Script with user types, computed and identity columns, named defaults, special indexes, triggers, routines and odd names.</summary>
    private const string Setup = """
        CREATE SCHEMA app;
        GO
        CREATE SCHEMA [odd ]]one];
        GO
        CREATE SCHEMA empty;
        GO
        CREATE TYPE app.email FROM nvarchar(200) NOT NULL;
        GO
        CREATE SEQUENCE app.numbers AS bigint START WITH 5 INCREMENT BY 2;
        CREATE TABLE app.customers (
          id int IDENTITY(100, 5) NOT NULL CONSTRAINT pk_customers PRIMARY KEY NONCLUSTERED,
          code varchar(20) NOT NULL CONSTRAINT df_code DEFAULT 'none',
          email app.email,
          price decimal(38,10),
          total AS (price * 2) PERSISTED,
          half AS (price / 2),
          created datetimeoffset(3) DEFAULT SYSDATETIMEOFFSET(),
          n bigint CONSTRAINT df_n DEFAULT NEXT VALUE FOR app.numbers,
          stamp rowversion,
          place hierarchyid,
          area geography,
          anything sql_variant,
          document xml,
          picture varbinary(max),
          note nvarchar(max) COLLATE Latin1_General_BIN2,
          cost money,
          token uniqueidentifier ROWGUIDCOL,
          ratio float(24),
          seldom int SPARSE,
          CONSTRAINT uq_code UNIQUE CLUSTERED (code),
          CONSTRAINT price_positive CHECK (price > 0),
          CONSTRAINT odd CHECK (code <> '' AND price < 1000)
        );
        EXEC sp_addextendedproperty N'MS_Description', N'Everyone who''s bought', N'SCHEMA', N'app', N'TABLE', N'customers';
        EXEC sp_addextendedproperty N'MS_Description', N'Short code', N'SCHEMA', N'app', N'TABLE', N'customers', N'COLUMN', N'code';
        CREATE TABLE app.orders (
          customer_id int NOT NULL DEFAULT 1, line smallint NOT NULL, note nvarchar(50),
          CONSTRAINT pk_orders PRIMARY KEY (customer_id, line),
          CONSTRAINT orders_customer FOREIGN KEY (customer_id) REFERENCES app.customers (id) ON DELETE CASCADE ON UPDATE SET DEFAULT
        );
        CREATE INDEX ix_part ON app.customers (code, price DESC) INCLUDE (n) WHERE price > 5;
        CREATE UNIQUE INDEX [ux ]]mail] ON app.customers (email);
        CREATE TABLE [odd ]]one].[My ]]table x] ([a b] int NOT NULL CONSTRAINT [pk ]]x] PRIMARY KEY, [q]]r] nvarchar(10));
        CREATE TABLE [odd ]]one].customers (id int, s int);
        GO
        CREATE VIEW app.v AS SELECT id, code + 'x' AS c FROM app.customers;
        GO
        CREATE VIEW [odd ]]one].[w w] AS SELECT * FROM app.v;
        GO
        CREATE VIEW app.counted WITH SCHEMABINDING AS SELECT note, COUNT_BIG(*) AS n FROM app.orders GROUP BY note
        GO
        CREATE UNIQUE CLUSTERED INDEX ix_counted ON app.counted (note);
        GO
        CREATE FUNCTION app.twice(@x int, @y int = 3) RETURNS int AS BEGIN RETURN @x * 2 + @y END;
        GO
        CREATE FUNCTION app.listed(@x int) RETURNS TABLE AS RETURN SELECT id FROM app.customers WHERE id > @x;
        GO
        CREATE PROCEDURE app.go_on @a int OUTPUT, @b nvarchar(max) = N'b' AS SET @a = @a + 1;
        GO
        CREATE TRIGGER app.t1 ON app.customers AFTER INSERT, UPDATE AS SET NOCOUNT ON;
        GO
        CREATE TRIGGER app.t2 ON app.customers INSTEAD OF DELETE AS SET NOCOUNT ON;
        GO
        DISABLE TRIGGER app.t2 ON app.customers;
        GO
        USE [NAME ]] 2];
        CREATE TABLE dbo.Things (Id int NOT NULL IDENTITY CONSTRAINT PK_Things PRIMARY KEY, Word varchar(10) DEFAULT 'a', Plain varchar(10) COLLATE SQL_Latin1_General_CP1_CI_AS);
        CREATE INDEX IX_Word ON dbo.Things (Word) WHERE Word > 'a';
        CREATE TABLE dbo.things (id int);
        GO
        USE [NAME];
        """;

    /// <summary>Entries of the explorer.</summary>
    private const string ExpectedTree = """
        Schema app
        Table customers rows 0
          Column id | int [Required, PrimaryKey]
          Column code | varchar(20) [Required, Unique]
          Column email | [app].[email] [Required]
          Column price | decimal(38,10)
          Column total | decimal(38,8)
          Column half | decimal(38,10)
          Column created | datetimeoffset(3)
          Column n | bigint
          Column stamp | rowversion [Required]
          Column place | hierarchyid
          Column area | geography
          Column anything | sql_variant
          Column document | xml
          Column picture | varbinary(max)
          Column note | nvarchar(max)
          Column cost | money
          Column token | uniqueidentifier
          Column ratio | real
          Column seldom | int
          Folder Keys and checks | 4
            Key pk_customers | Primary key: id
            Key uq_code | Unique: code
            Check odd | [code]<>'' AND [price]<(1000)
            Check price_positive | [price]>(0)
          Folder Indexes | 2
            Index ix_part | code, price where [price]>(5)
            Index ux ]mail | Unique: email
          Folder Triggers | 2
            Trigger t1 | After insert, update
            Trigger t2 | Instead of delete, disabled
        Table orders rows 0
          Column customer_id | int [Required, PrimaryKey, ForeignKey]
          Column line | smallint [Required, PrimaryKey]
          Column note | nvarchar(50)
          Folder Keys and checks | 1
            Key pk_orders | Primary key: customer_id, line
          Folder Foreign keys | 1
            ForeignKey orders_customer | customer_id → customers (id)
        View counted
          Column note | nvarchar(50)
          Column n | bigint
          Folder Indexes | 1
            Index ix_counted | Unique: note
        View v
          Column id | int
          Column c | varchar(21)
        Folder Sequences | 1
          Sequence numbers
        Folder Functions | 3
          Routine go_on | Procedure
          Routine listed | returns table
          Routine twice | returns int
        Schema dbo

        Schema empty

        Schema odd ]one
        Table customers rows 0
          Column id | int
          Column s | int
        Table My ]table x rows 0
          Column a b | int [Required, PrimaryKey]
          Column q]r | nvarchar(10)
          Folder Keys and checks | 1
            Key pk ]x | Primary key: a b
        View w w
          Column id | int
          Column c | varchar(21)
        """;

    /// <summary>Facts of every table and view.</summary>
    private const string ExpectedTables = """
        View app.counted
          note: nvarchar(50)
          n: bigint
          unique index ix_counted(note) using CLUSTERED
        Table app.customers rows 0 -- Everyone who's bought
          id: int required identity
          code: varchar(20) required default ('none')
          email: [app].[email] required
          price: decimal(38,10)
          total: decimal(38,8) computed [price]*(2)
          half: decimal(38,10) computed [price]/(2)
          created: datetimeoffset(3) default (sysdatetimeoffset())
          n: bigint default (NEXT VALUE FOR [app].[numbers])
          stamp: rowversion required
          place: hierarchyid
          area: geography
          anything: sql_variant
          document: xml
          picture: varbinary(max)
          note: nvarchar(max)
          cost: money
          token: uniqueidentifier
          ratio: real
          seldom: int
          primary key pk_customers(id)
          unique uq_code(code)
          check odd([code]<>'' AND [price]<(1000))
          check price_positive([price]>(0))
          index ix_part(code + price) where [price]>(5)
          unique index ux ]mail(email)
          trigger t1 AFTER INSERT, UPDATE
          trigger t2 INSTEAD OF DELETE, DISABLED
        Table app.orders rows 0
          customer_id: int required default ((1))
          line: smallint required
          note: nvarchar(50)
          primary key pk_orders(customer_id, line)
          foreign key orders_customer(customer_id) to app.customers(id) on delete CASCADE on update SET DEFAULT
        View app.v
          id: int identity
          c: varchar(21)
        Table odd ]one.customers rows 0
          id: int
          s: int
        Table odd ]one.My ]table x rows 0
          a b: int required
          q]r: nvarchar(10)
          primary key pk ]x(a b)
        View odd ]one.w w
          id: int identity
          c: varchar(21)
        """;

    /// <summary>Statements that create the customer table again.</summary>
    private const string ExpectedDefinition = """
        CREATE TABLE [app].[customers] (
            [id] int IDENTITY(100,5) NOT NULL,
            [code] varchar(20) NOT NULL CONSTRAINT [df_code] DEFAULT ('none'),
            [email] [app].[email] NOT NULL,
            [price] decimal(38,10) NULL,
            [total] AS ([price]*(2)) PERSISTED,
            [half] AS ([price]/(2)),
            [created] datetimeoffset(3) NULL DEFAULT (sysdatetimeoffset()),
            [n] bigint NULL CONSTRAINT [df_n] DEFAULT (NEXT VALUE FOR [app].[numbers]),
            [stamp] rowversion NOT NULL,
            [place] hierarchyid NULL,
            [area] geography NULL,
            [anything] sql_variant NULL,
            [document] xml NULL,
            [picture] varbinary(max) NULL,
            [note] nvarchar(max) COLLATE Latin1_General_BIN2 NULL,
            [cost] money NULL,
            [token] uniqueidentifier NULL ROWGUIDCOL,
            [ratio] real NULL,
            [seldom] int SPARSE NULL,
            CONSTRAINT [pk_customers] PRIMARY KEY NONCLUSTERED ([id]),
            CONSTRAINT [uq_code] UNIQUE CLUSTERED ([code]),
            CONSTRAINT [odd] CHECK ([code]<>'' AND [price]<(1000)),
            CONSTRAINT [price_positive] CHECK ([price]>(0))
        );
        CREATE NONCLUSTERED INDEX [ix_part] ON [app].[customers] ([code], [price] DESC) INCLUDE ([n]) WHERE [price]>(5);
        CREATE UNIQUE NONCLUSTERED INDEX [ux ]]mail] ON [app].[customers] ([email]);
        EXEC sp_addextendedproperty N'MS_Description', N'Everyone who''s bought', N'SCHEMA', N'app', N'TABLE', N'customers';
        EXEC sp_addextendedproperty N'MS_Description', N'Short code', N'SCHEMA', N'app', N'TABLE', N'customers', N'COLUMN', N'code';
        """;

    /// <summary>The explorer lists schemas, also empty ones, tables, views, folders and column badges.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ListsEverything()
    {
        await using var server = await CatalogServer.OpenSqlServerAsync(Setup);
        if (server is null)
        {
            return;
        }

        // The other databases of the server belong to other tests.
        var text = new StringBuilder();
        foreach (var item in await CatalogText.ChildrenAsync(server.Session.Catalog, null))
        {
            if (item.Kind is CatalogKind.Schema)
            {
                _ = text.Append("Schema ").AppendLine(item.Name).AppendLine(await CatalogText.TreeAsync(server.Session.Catalog, item));
            }
        }

        await Assert.That(text.ToString().ReplaceLineEndings("\n").TrimEnd()).IsEqualTo(ExpectedTree);
    }

    /// <summary>One table and the whole database have the same complete definitions.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DescribesTables()
    {
        await using var server = await CatalogServer.OpenSqlServerAsync(Setup);
        if (server is null)
        {
            return;
        }

        var tables = await server.Session.Catalog.DatabaseModelAsync(null, null, CancellationToken.None);
        foreach (var table in tables)
        {
            var one = await server.Session.DescribeAsync(table.Item, CancellationToken.None);
            await Assert.That(CatalogText.Describe(one)).IsEqualTo(CatalogText.Describe(table));
            await Assert.That(one.Definition).IsEqualTo(table.Definition);
        }

        await Assert.That(CatalogText.Describe(tables)).IsEqualTo(ExpectedTables);
    }

    /// <summary>A generated definition has everything that the table was created with.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task WritesDefinitions()
    {
        await using var server = await CatalogServer.OpenSqlServerAsync(Setup);
        if (server is null)
        {
            return;
        }

        var customers = await server.Session.DescribeAsync(new(CatalogKind.Table, Customers, App), CancellationToken.None);
        await Assert.That(customers.Bytes).IsNotNull();
        await Assert.That(customers.Definition).IsEqualTo(ExpectedDefinition);
    }

    /// <summary>Generated definitions create the same tables again.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DefinitionsRunAgain()
    {
        await using var server = await CatalogServer.OpenSqlServerAsync(Setup);
        if (server is null)
        {
            return;
        }

        var catalog = server.Session.Catalog;
        var view = await catalog.DescribeAsync(new(CatalogKind.View, "counted", App), CancellationToken.None);
        _ = await server.Session.ExecuteAsync($"DROP VIEW app.counted;\nGO\n{view.Definition}", CancellationToken.None);
        await Assert.That((await catalog.DescribeAsync(view.Item, CancellationToken.None)).Definition).IsEqualTo(view.Definition);
        _ = await server.Session.ExecuteAsync("DROP VIEW app.counted; DROP TABLE app.orders;", CancellationToken.None);
        foreach (var (schema, name) in ((string, string)[])[(App, Customers), (Odd, "My ]table x")])
        {
            var item = new CatalogItem(CatalogKind.Table, name, schema);
            var before = await catalog.DescribeAsync(item, CancellationToken.None);
            var script = $"DROP TABLE {server.Session.Dialect.Relation(item)};\nGO\n{before.Definition}";
            _ = await server.Session.ExecuteAsync(script, CancellationToken.None);
            var after = await catalog.DescribeAsync(item, CancellationToken.None);
            await Assert.That(CatalogText.Describe(after)).IsEqualTo(CatalogText.Describe(before with { Triggers = [] }));
            await Assert.That(after.Definition).IsEqualTo(before.Definition);
        }
    }

    /// <summary>Columns keep their numbering, collation, storage, comment and the name of their default when they change.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ColumnsKeepTheirAttributes()
    {
        await using var server = await CatalogServer.OpenSqlServerAsync("""
            CREATE TABLE notes (
                id int IDENTITY(10,5) NOT NULL CONSTRAINT [the ]] key] PRIMARY KEY NONCLUSTERED,
                title varchar(20) COLLATE Latin1_General_100_BIN2 NOT NULL CONSTRAINT [title's default] DEFAULT 'a',
                extra nvarchar(30) SPARSE NULL,
                token uniqueidentifier ROWGUIDCOL NOT NULL DEFAULT NEWSEQUENTIALID(),
                [a ) flag] bit NOT NULL DEFAULT 1,
                size AS LEN(title) PERSISTED,
                CONSTRAINT [title is written] CHECK (title <> ''));
            CREATE CLUSTERED INDEX [by title] ON notes (title DESC);
            CREATE INDEX [with (more)] ON notes (title) INCLUDE (token, [a ) flag]) WHERE title <> 'x';
            INSERT INTO notes (title, extra) VALUES ('first', N'é');
            EXEC sp_addextendedproperty N'MS_Description', N'it''s (the) title', N'SCHEMA', N'dbo', N'TABLE', N'notes', N'COLUMN', N'title'
            """);
        if (server is null)
        {
            return;
        }

        var session = server.Session;
        var item = new CatalogItem(CatalogKind.Table, "notes", "dbo");
        var stored = await session.DescribeAsync(item, CancellationToken.None);
        var after = DialectEdit.Retype(DialectEdit.Retype(DialectEdit.Start(stored), "title", "varchar(60)"), "extra", "nvarchar(max)");
        var steps = session.Dialect.Alter(stored, DialectEdit.Rename(after, "token", "the token"));
        _ = await session.ExecuteAsync(session.Dialect.Script(steps), CancellationToken.None);
        var changed = (await session.DescribeAsync(item, CancellationToken.None)).Definition;
        await Assert.That(changed).IsEqualTo(stored.Definition!
            .Replace("[title] varchar(20)", "[title] varchar(60)", StringComparison.Ordinal)
            .Replace("[extra] nvarchar(30)", "[extra] nvarchar(max)", StringComparison.Ordinal)
            .Replace("[token]", "[the token]", StringComparison.Ordinal));
        foreach (var part in (string[])[
            "[id] int IDENTITY(10,5) NOT NULL",
            "COLLATE Latin1_General_100_BIN2 NOT NULL CONSTRAINT [title's default] DEFAULT ('a')",
            "SPARSE",
            "ROWGUIDCOL",
            "PERSISTED",
            "([title] DESC)",
            "([title]) INCLUDE ([the token], [a ) flag])",
            "N'it''s (the) title'"])
        {
            await Assert.That(changed).Contains(part);
        }

        _ = await session.ExecuteAsync("INSERT INTO notes (extra) VALUES (N'second')", CancellationToken.None);
        const string rows = "SELECT CONCAT(MIN(id), ' ', MAX(id), ' ', MIN(title) COLLATE DATABASE_DEFAULT, ' ', MIN(extra), ' ', SUM(size)) FROM notes";
        await Assert.That(await SessionReader.TextAsync(session, rows)).IsEqualTo("10 15 a é 6");
    }

    /// <summary>Another database of the server is read with its own collation and the case of its names.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReadsOtherDatabase()
    {
        await using var server = await CatalogServer.OpenSqlServerAsync(Setup);
        if (server is null)
        {
            return;
        }

        var catalog = server.Session.Catalog;
        var name = $"{server.Name} ] 2";
        var schema = new CatalogItem(CatalogKind.Schema, "dbo", "dbo", null, name);
        await Assert.That(CatalogText.Items(await CatalogText.ChildrenAsync(catalog, new(CatalogKind.Database, name)))).IsEqualTo($"Schema {name}.dbo.dbo");
        var tables = await catalog.DatabaseModelAsync(schema, null, CancellationToken.None);
        var one = await catalog.DescribeAsync(new(CatalogKind.Table, "Things", "dbo", null, name), CancellationToken.None);
        await Assert.That(tables.Count).IsEqualTo(1 + 1);
        await Assert.That(one.Definition).IsEqualTo("""
            CREATE TABLE [dbo].[Things] (
                [Id] int IDENTITY(1,1) NOT NULL,
                [Word] varchar(10) NULL DEFAULT ('a'),
                [Plain] varchar(10) COLLATE SQL_Latin1_General_CP1_CI_AS NULL,
                CONSTRAINT [PK_Things] PRIMARY KEY ([Id])
            );
            CREATE NONCLUSTERED INDEX [IX_Word] ON [dbo].[Things] ([Word]) WHERE [Word]>'a';
            """);
    }

    /// <summary>A search finds tables before columns, and views, functions, foreign keys and defaults are found before a change.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SearchesAndFindsDependents()
    {
        await using var server = await CatalogServer.OpenSqlServerAsync(Setup);
        if (server is null)
        {
            return;
        }

        var catalog = server.Session.Catalog;
        await Assert.That(CatalogText.Items(await catalog.SearchAsync("CUST", SearchLimit, CancellationToken.None))).IsEqualTo("""
            Table app.customers
            Table odd ]one.customers
            Column app.orders.customer_id | int
            """);
        await Assert.That(CatalogText.Items(await catalog.SearchAsync("customers.co", SearchLimit, CancellationToken.None))).IsEqualTo("""
            Column app.customers.code | varchar(20)
            Column app.customers.cost | money
            """);
        await Assert.That(CatalogText.Dependents(await catalog.DependentsAsync(new(CatalogKind.Table, Customers, App), CancellationToken.None))).IsEqualTo("""
            ForeignKey: Table app.orders | orders_customer
            View: View app.v
            Routine: Routine app.listed
            """);
        await Assert.That(CatalogText.Dependents(await catalog.DependentsAsync(new(CatalogKind.Column, "code", App) { Owner = Customers }, CancellationToken.None))).IsEqualTo("""
            Key: Key app.customers.uq_code | Unique: code
            Check: Check app.customers.odd | [code]<>'' AND [price]<(1000)
            Index: Index app.customers.ix_part | code, price where [price]>(5)
            View: View app.v
            """);
        await Assert.That(CatalogText.Dependents(await catalog.DependentsAsync(new(CatalogKind.Column, "note", App) { Owner = "orders" }, CancellationToken.None))).IsEqualTo("""
            View: View app.counted
            """);
        await Assert.That(CatalogText.Dependents(await catalog.DependentsAsync(new(CatalogKind.Column, "id", App) { Owner = "v" }, CancellationToken.None))).IsEqualTo("""
            View: View odd ]one.w w
            """);
        await Assert.That(CatalogText.Dependents(await catalog.DependentsAsync(new(CatalogKind.Sequence, "numbers", App), CancellationToken.None)))
            .IsEqualTo("Default: Column app.customers.n | (NEXT VALUE FOR [app].[numbers])");

        // Only owners may read what uses an entry. Others still see the foreign keys.
        _ = await server.Session.ExecuteAsync("CREATE USER few WITHOUT LOGIN; GRANT SELECT, VIEW DEFINITION ON SCHEMA::app TO few", CancellationToken.None);
        var limited = SqlServerCatalog.Create((sql, parameters, token) => server.Session.QueryAsync($"EXECUTE AS USER = 'few'; {sql}; REVERT", parameters, token));
        await Assert.That(CatalogText.Dependents(await limited.DependentsAsync(new(CatalogKind.Table, Customers, App), CancellationToken.None)))
            .IsEqualTo("ForeignKey: Table app.orders | orders_customer");
    }

    /// <summary>Sequences and routines have details and their original statements.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DescribesPrograms()
    {
        await using var server = await CatalogServer.OpenSqlServerAsync($"{Setup}\nGO\nSELECT NEXT VALUE FOR app.numbers; SELECT NEXT VALUE FOR app.numbers;");
        if (server is null)
        {
            return;
        }

        var catalog = server.Session.Catalog;
        var sequence = await catalog.SequenceAsync(new(CatalogKind.Sequence, "numbers", App), CancellationToken.None);
        await Assert.That($"{sequence.Start} {sequence.Increment} {sequence.Current}").IsEqualTo("5 2 7");
        const string limits = "MINVALUE -9223372036854775808 MAXVALUE 9223372036854775807";
        await Assert.That(sequence.Definition).IsEqualTo($"CREATE SEQUENCE [app].[numbers] AS bigint START WITH 5 INCREMENT BY 2 {limits}");
        var twice = await catalog.RoutineAsync(new(CatalogKind.Routine, "twice", App), CancellationToken.None);
        await Assert.That(twice.Parameters).IsEquivalentTo([new ParameterModel("@x", "int", "IN"), new("@y", "int", "IN", "3")]);
        await Assert.That(twice.Returns).IsEqualTo("int");
        await Assert.That(twice.Definition).StartsWith("CREATE FUNCTION app.twice(@x int, @y int = 3)");
        var procedure = await catalog.RoutineAsync(new(CatalogKind.Routine, "go_on", App), CancellationToken.None);
        await Assert.That(procedure.Parameters).IsEquivalentTo([new ParameterModel("@a", "int", "OUT"), new("@b", "nvarchar(max)", "IN", "N'b'")]);
        await Assert.That(procedure.Definition).IsEqualTo("CREATE PROCEDURE app.go_on @a int OUTPUT, @b nvarchar(max) = N'b' AS SET @a = @a + 1;");
    }
}
