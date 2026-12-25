// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Tests.Data.Schema;

/// <summary>Checks the catalog of a PostgreSQL server when one is configured.</summary>
public sealed class PostgreSqlCatalogTests
{
    /// <summary>First schema of the script.</summary>
    private const string App = "app";

    /// <summary>Second schema of the script.</summary>
    private const string Odd = "odd one";

    /// <summary>Table whose name exists in two schemas.</summary>
    private const string Customers = "customers";

    /// <summary>Results requested from a search.</summary>
    private const int SearchLimit = 20;

    /// <summary>Script with user types, computed and identity columns, cyclic references, special indexes, partitions, inheritance and odd names.</summary>
    private const string Setup = """
        CREATE SCHEMA app;
        CREATE SCHEMA "odd one";
        CREATE TYPE app.mood AS ENUM ('good','bad');
        CREATE DOMAIN app.email AS text CHECK (VALUE LIKE '%@%');
        CREATE SEQUENCE app.numbers START 5 INCREMENT 2;
        CREATE TABLE app.customers (
          id integer GENERATED ALWAYS AS IDENTITY (START WITH 100) PRIMARY KEY,
          code varchar(20) NOT NULL DEFAULT 'none',
          email app.email,
          mood app.mood DEFAULT 'good',
          price numeric(10,2) CONSTRAINT price_positive CHECK (price > 0),
          total numeric GENERATED ALWAYS AS (price * 2) STORED,
          tags text[],
          created timestamptz DEFAULT now(),
          n bigint DEFAULT nextval('app.numbers'),
          favourite integer,
          CONSTRAINT customers_code_key UNIQUE (code),
          CONSTRAINT odd CHECK (code <> '' AND price < 1000)
        );
        COMMENT ON TABLE app.customers IS 'Everyone who''s bought';
        COMMENT ON COLUMN app.customers.code IS 'Short code';
        CREATE TABLE app.orders (
          customer_id integer NOT NULL, line smallint NOT NULL, note text COLLATE "C",
          PRIMARY KEY (customer_id, line),
          CONSTRAINT orders_customer FOREIGN KEY (customer_id) REFERENCES app.customers (id) ON DELETE CASCADE ON UPDATE SET NULL
        );
        ALTER TABLE app.customers ADD CONSTRAINT cyc FOREIGN KEY (id, favourite) REFERENCES app.orders (customer_id, line) DEFERRABLE INITIALLY DEFERRED;
        CREATE INDEX ix_part ON app.customers (lower(code), price DESC) WHERE price > 5;
        CREATE UNIQUE INDEX ux_mail ON app.customers (email) INCLUDE (code);
        CREATE INDEX ix_gin ON app.customers USING gin (tags);
        CREATE TABLE "odd one"."My ""table"" x" ("a b" int PRIMARY KEY, "q""r" text);
        CREATE TABLE "odd one".customers (id int, s serial);
        CREATE VIEW app.v AS SELECT id, code || 'x' AS c FROM app.customers;
        CREATE MATERIALIZED VIEW app.mv AS SELECT count(*) AS n FROM app.orders;
        CREATE UNIQUE INDEX ux_mv ON app.mv (n);
        CREATE VIEW "odd one".w AS SELECT * FROM app.v;
        CREATE FUNCTION app.twice(x integer, y integer DEFAULT 3) RETURNS integer LANGUAGE sql AS $$ SELECT x * 2 + y $$;
        CREATE FUNCTION app.twice(x text) RETURNS text LANGUAGE sql AS $$ SELECT x || x $$;
        CREATE PROCEDURE app.go(INOUT a integer) LANGUAGE plpgsql AS $$ BEGIN a := a + 1; END $$;
        CREATE FUNCTION app.trg() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RETURN NEW; END $$;
        CREATE TRIGGER t1 BEFORE INSERT OR UPDATE OF code ON app.customers FOR EACH ROW EXECUTE FUNCTION app.trg();
        CREATE TABLE app.parts (id int, d date) PARTITION BY RANGE (d);
        CREATE TABLE app.parts_1 PARTITION OF app.parts FOR VALUES FROM ('2020-01-01') TO ('2021-01-01');
        CREATE UNLOGGED TABLE app.fast (id int);
        CREATE FUNCTION app.usesit() RETURNS bigint LANGUAGE sql AS $$ SELECT count(*) FROM app.customers $$;
        CREATE TABLE app.child (extra int) INHERITS (app.fast);
        """;

    /// <summary>Entries of the explorer.</summary>
    private const string ExpectedTree = """
        Schema app
          Table child
            Column id | integer
            Column extra | integer
          Table customers
            Column id | integer [Required, PrimaryKey, ForeignKey]
            Column code | character varying(20) [Required, Unique]
            Column email | app.email
            Column mood | app.mood
            Column price | numeric(10,2)
            Column total | numeric
            Column tags | text[]
            Column created | timestamp with time zone
            Column n | bigint
            Column favourite | integer [ForeignKey]
            Folder Keys and checks | 4
              Key customers_pkey | Primary key: id
              Key customers_code_key | Unique: code
              Check odd | code::text <> ''::text AND price < 1000::numeric
              Check price_positive | price > 0::numeric
            Folder Foreign keys | 1
              ForeignKey cyc | id, favourite → orders (customer_id, line)
            Folder Indexes | 3
              Index ix_gin | tags
              Index ix_part | lower(code::text), price where price > 5::numeric
              Index ux_mail | Unique: email
            Folder Triggers | 1
              Trigger t1 | Before insert or update
          Table fast
            Column id | integer
          Table orders
            Column customer_id | integer [Required, PrimaryKey, ForeignKey]
            Column line | smallint [Required, PrimaryKey]
            Column note | text
            Folder Keys and checks | 1
              Key orders_pkey | Primary key: customer_id, line
            Folder Foreign keys | 1
              ForeignKey orders_customer | customer_id → customers (id)
          Table parts | Partitioned table
            Column id | integer
            Column d | date
          Table parts_1 | Partition
            Column id | integer
            Column d | date
          View mv | Materialized view rows 1
            Column n | bigint
            Folder Indexes | 1
              Index ux_mv | Unique: n
          View v
            Column id | integer
            Column c | text
          Folder Sequences | 1
            Sequence numbers
          Folder Functions | 5
            Routine go | (INOUT a integer) Procedure
            Routine trg | () returns trigger
            Routine twice | (x integer, y integer) returns integer
            Routine twice | (x text) returns text
            Routine usesit | () returns bigint
        Schema odd one
          Table customers
            Column id | integer
            Column s | integer [Required]
          Table My "table" x
            Column a b | integer [Required, PrimaryKey]
            Column q"r | text
            Folder Keys and checks | 1
              Key My "table" x_pkey | Primary key: a b
          View w
            Column id | integer
            Column c | text
          Folder Sequences | 1
            Sequence customers_s_seq | customers.s
        Schema public
        """;

    /// <summary>Facts of every table and view.</summary>
    private const string ExpectedTables = """
        Table app.child
          id: integer
          extra: integer
        Table app.customers -- Everyone who's bought
          id: integer required identity
          code: character varying(20) required default 'none'::character varying
          email: app.email
          mood: app.mood default 'good'::app.mood
          price: numeric(10,2)
          total: numeric computed price * (2)::numeric
          tags: text[]
          created: timestamp with time zone default now()
          n: bigint default nextval('app.numbers'::regclass)
          favourite: integer
          primary key customers_pkey(id)
          unique customers_code_key(code)
          foreign key cyc(id, favourite) to app.orders(customer_id, line)
          check odd(code::text <> ''::text AND price < 1000::numeric)
          check price_positive(price > 0::numeric)
          index ix_gin(tags) using gin
          index ix_part(lower(code::text) + price) where price > 5::numeric
          unique index ux_mail(email)
          trigger t1 BEFORE INSERT OR UPDATE
        Table app.fast
          id: integer
        View app.mv is MATERIALIZED VIEW rows 1
          n: bigint
          unique index ux_mv(n)
        Table app.orders
          customer_id: integer required
          line: smallint required
          note: text
          primary key orders_pkey(customer_id, line)
          foreign key orders_customer(customer_id) to app.customers(id) on delete CASCADE on update SET NULL
        Table app.parts is PARTITIONED TABLE
          id: integer
          d: date
        Table app.parts_1 is PARTITION
          id: integer
          d: date
        View app.v
          id: integer
          c: text
        Table odd one.customers
          id: integer
          s: integer required default nextval('"odd one".customers_s_seq'::regclass)
        Table odd one.My "table" x
          a b: integer required
          q"r: text
          primary key My "table" x_pkey(a b)
        View odd one.w
          id: integer
          c: text
        """;

    /// <summary>Statements that create the customer table again.</summary>
    private const string ExpectedDefinition = """
        CREATE TABLE app.customers (
            id integer GENERATED ALWAYS AS IDENTITY (START WITH 100 INCREMENT BY 1) NOT NULL,
            code character varying(20) DEFAULT 'none'::character varying NOT NULL,
            email app.email,
            mood app.mood DEFAULT 'good'::app.mood,
            price numeric(10,2),
            total numeric GENERATED ALWAYS AS ((price * (2)::numeric)) STORED,
            tags text[],
            created timestamp with time zone DEFAULT now(),
            n bigint DEFAULT nextval('app.numbers'::regclass),
            favourite integer,
            CONSTRAINT customers_pkey PRIMARY KEY (id),
            CONSTRAINT customers_code_key UNIQUE (code),
            CONSTRAINT odd CHECK ((((code)::text <> ''::text) AND (price < (1000)::numeric))),
            CONSTRAINT price_positive CHECK ((price > (0)::numeric)),
            CONSTRAINT cyc FOREIGN KEY (id, favourite) REFERENCES app.orders(customer_id, line) DEFERRABLE INITIALLY DEFERRED
        );
        CREATE INDEX ix_gin ON app.customers USING gin (tags);
        CREATE INDEX ix_part ON app.customers USING btree (lower((code)::text), price DESC) WHERE (price > (5)::numeric);
        CREATE UNIQUE INDEX ux_mail ON app.customers USING btree (email) INCLUDE (code);
        COMMENT ON TABLE app.customers IS 'Everyone who''s bought';
        COMMENT ON COLUMN app.customers.code IS 'Short code';
        """;

    /// <summary>The explorer lists schemas, tables, views, folders and column badges.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ListsEverything()
    {
        await using var server = await CatalogServer.OpenPostgreSqlAsync(Setup);
        if (server is null)
        {
            return;
        }

        await Assert.That(await CatalogText.TreeAsync(server.Session.Catalog, null)).IsEqualTo(ExpectedTree);
    }

    /// <summary>One table and the whole database have the same complete definitions.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DescribesTables()
    {
        await using var server = await CatalogServer.OpenPostgreSqlAsync(Setup);
        if (server is null)
        {
            return;
        }

        var tables = await server.Session.Catalog.DatabaseModelAsync(null, null, CancellationToken.None);
        await Assert.That(CatalogText.Describe(tables)).IsEqualTo(ExpectedTables);
        foreach (var table in tables)
        {
            var one = await server.Session.DescribeAsync(table.Item, CancellationToken.None);
            await Assert.That(CatalogText.Describe(one)).IsEqualTo(CatalogText.Describe(table));
            await Assert.That(one.Definition).IsEqualTo(table.Definition);
        }

        var customers = await server.Session.DescribeAsync(new(CatalogKind.Table, Customers, App), CancellationToken.None);
        await Assert.That(customers.Bytes ?? 0).IsGreaterThan(0);
        await Assert.That(customers.Definition).IsEqualTo(ExpectedDefinition);
    }

    /// <summary>Generated definitions create the same tables again.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DefinitionsRunAgain()
    {
        await using var server = await CatalogServer.OpenPostgreSqlAsync(Setup);
        if (server is null)
        {
            return;
        }

        var catalog = server.Session.Catalog;
        foreach (var name in (string[])[Customers, "My \"table\" x"])
        {
            var item = new CatalogItem(CatalogKind.Table, name, Odd);
            var before = await catalog.DescribeAsync(item, CancellationToken.None);
            _ = await server.Session.ExecuteAsync($"DROP TABLE \"{Odd}\".\"{name.Replace("\"", "\"\"", StringComparison.Ordinal)}\"; {before.Definition}", CancellationToken.None);
            await Assert.That(CatalogText.Describe(await catalog.DescribeAsync(item, CancellationToken.None))).IsEqualTo(CatalogText.Describe(before));
        }

        var view = await catalog.DescribeAsync(new(CatalogKind.View, "mv", App), CancellationToken.None);
        _ = await server.Session.ExecuteAsync($"DROP MATERIALIZED VIEW app.mv; {view.Definition}", CancellationToken.None);
        await Assert.That((await catalog.DescribeAsync(view.Item, CancellationToken.None)).Definition).IsEqualTo(view.Definition);
    }

    /// <summary>A search finds tables before columns, and views, foreign keys, defaults and partitions are found before a change.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SearchesAndFindsDependents()
    {
        await using var server = await CatalogServer.OpenPostgreSqlAsync(Setup);
        if (server is null)
        {
            return;
        }

        var catalog = server.Session.Catalog;
        await Assert.That(CatalogText.Items(await catalog.SearchAsync("CUST", SearchLimit, CancellationToken.None))).IsEqualTo("""
            Table app.customers
            Table odd one.customers
            Column app.orders.customer_id | integer
            """);
        await Assert.That(CatalogText.Items(await catalog.SearchAsync("customers.co", SearchLimit, CancellationToken.None))).IsEqualTo("Column app.customers.code | character varying(20)");
        await Assert.That(CatalogText.Dependents(await catalog.DependentsAsync(new(CatalogKind.Table, Customers, App), CancellationToken.None))).IsEqualTo("""
            ForeignKey: Table app.orders | orders_customer
            View: View app.v
            """);
        await Assert.That(CatalogText.Dependents(await catalog.DependentsAsync(new(CatalogKind.Column, "code", App) { Owner = Customers }, CancellationToken.None))).IsEqualTo("""
            Key: Key app.customers.customers_code_key | Unique: code
            Check: Check app.customers.odd | code::text <> ''::text AND price < 1000::numeric
            Index: Index app.customers.ix_part | lower(code::text), price where price > 5::numeric
            View: View app.v
            """);
        await Assert.That(CatalogText.Dependents(await catalog.DependentsAsync(new(CatalogKind.Sequence, "numbers", App), CancellationToken.None)))
            .IsEqualTo("Default: Column app.customers.n | nextval('app.numbers'::regclass)");
        await Assert.That(CatalogText.Dependents(await catalog.DependentsAsync(new(CatalogKind.Table, "parts", App), CancellationToken.None))).IsEqualTo("Inheritance: Table app.parts_1");
    }

    /// <summary>Sequences and functions have details and their original statements.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DescribesPrograms()
    {
        await using var server = await CatalogServer.OpenPostgreSqlAsync($"{Setup}\nSELECT nextval('app.numbers');");
        if (server is null)
        {
            return;
        }

        var catalog = server.Session.Catalog;
        var sequence = await catalog.SequenceAsync(new(CatalogKind.Sequence, "numbers", App), CancellationToken.None);
        await Assert.That($"{sequence.Start} {sequence.Increment} {sequence.Current}").IsEqualTo("5 2 5");
        await Assert.That((await catalog.SequenceAsync(new(CatalogKind.Sequence, "customers_s_seq", Odd), CancellationToken.None)).Owner).IsEqualTo("customers.s");
        CatalogItem? overload = null;
        foreach (var item in await CatalogText.ChildrenAsync(catalog, new(CatalogKind.Folder, "Functions", App) { Contents = CatalogKind.Routine }))
        {
            overload = item is { Name: "twice", Arguments: "x integer, y integer" } ? item : overload;
        }

        var routine = await catalog.RoutineAsync(overload!, CancellationToken.None);
        await Assert.That(routine.Parameters[1]).IsEqualTo(new("y", "integer", "IN", "3"));
        await Assert.That(routine.Returns).IsEqualTo("integer");
        await Assert.That(routine.Definition).StartsWith("CREATE OR REPLACE FUNCTION app.twice(x integer, y integer DEFAULT 3)");
    }
}
