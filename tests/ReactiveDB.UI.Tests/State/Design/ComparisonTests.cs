// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.State.Design;
using ReactiveDB.UI.Tests.Data;

namespace ReactiveDB.UI.Tests.State.Design;

/// <summary>Tests the comparison of two structures and the scripts that make them equal.</summary>
public sealed class ComparisonTests
{
    /// <summary>Tables of the first structure. Two of them refer to each other.</summary>
    private const string Script = """
        CREATE SEQUENCE ids;
        CREATE TABLE customers(id INTEGER PRIMARY KEY DEFAULT nextval('ids'), email VARCHAR(80) NOT NULL UNIQUE, vip BOOLEAN DEFAULT FALSE, joined DATE);
        CREATE TABLE orders(id INTEGER PRIMARY KEY DEFAULT nextval('ids'), customer_id INTEGER REFERENCES customers(id), amount DECIMAL(10,2) DEFAULT 5, note VARCHAR(200), CHECK (amount > 0));
        CREATE INDEX orders_amount_idx ON orders(amount);
        CREATE TABLE teams(id INTEGER PRIMARY KEY DEFAULT nextval('ids'), leader_id INTEGER);
        CREATE TABLE people(id INTEGER PRIMARY KEY DEFAULT nextval('ids'), team_id INTEGER REFERENCES teams(id));
        ALTER TABLE teams ADD FOREIGN KEY (leader_id) REFERENCES people(id);
        """;

    /// <summary>Name of the table that is changed.</summary>
    private const string Orders = "orders";

    /// <summary>Name of a table that only the second structure has.</summary>
    private const string Extra = "archive";

    /// <summary>View of a table.</summary>
    private const string LargeOrders = "z_large";

    /// <summary>View of the other view. Its name comes first.</summary>
    private const string OrderIds = "a_ids";

    /// <summary>Views of the test.</summary>
    private const int ViewCount = 2;

    /// <summary>Tables with a reference.</summary>
    private const int ReferencedTables = 2;

    /// <summary>Tables in several schemas.</summary>
    private const int SchemaTables = 2;

    /// <summary>Tables of the script.</summary>
    private const int TableCount = 4;

    /// <summary>Lists every pair of engines.</summary>
    /// <returns>The names.</returns>
    public static IEnumerable<(string First, string Second)> Pairs()
    {
        foreach (var first in DesignSource.All())
        {
            foreach (var second in DesignSource.All())
            {
                yield return (first, second);
            }
        }
    }

    /// <summary>Verifies that a script makes two structures equal, whatever engines they use.</summary>
    /// <param name="first">Engine with the first structure.</param>
    /// <param name="second">Engine with the second structure.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [MethodDataSource(typeof(ComparisonTests), nameof(Pairs))]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ScriptsMakeStructuresEqual(string first, string second) => DesignSource.OpenAsync(DesignSource.Native, async (origin, main) =>
    {
        _ = await origin.ExecuteAsync(Script, CancellationToken.None);
        await DesignSource.OpenAsync(first, (source, sourceSchema) => DesignSource.OpenAsync(second, async (target, targetSchema) =>
        {
            var start = Side(origin, main);
            var (from, to) = (Side(source, sourceSchema), Side(target, targetSchema));
            await RequireChangeAsync(start, from, DifferenceKind.Missing, TableCount);
            await RequireSameAsync(start, from);
            await RequireChangeAsync(from, to, DifferenceKind.Missing, TableCount);
            await RequireSameAsync(from, to);
            await RequireSameAsync(to, from);

            var orders = target.Dialect.Relation(new(CatalogKind.Table, Orders, targetSchema));
            var archive = target.Dialect.Relation(new(CatalogKind.Table, Extra, targetSchema));
            _ = await target.ExecuteAsync($"ALTER TABLE {orders} DROP COLUMN note", CancellationToken.None);
            _ = await target.ExecuteAsync($"CREATE TABLE {archive}(id INTEGER PRIMARY KEY)", CancellationToken.None);
            var changed = await StructureComparison.ReadAsync(from, to, null, CancellationToken.None);
            await Assert.That(Find(changed, Orders).Details).Count().IsEqualTo(1);
            await Assert.That(Find(changed, Orders).Details[0]).StartsWith("Add column note");
            await Assert.That(Find(changed, Extra).Kind).IsEqualTo(DifferenceKind.Extra);
            await ApplyAsync(changed);
            await RequireSameAsync(from, to);
        }));
    });

    /// <summary>Verifies that a key which got a name while its table was written again counts as the same.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task NamesOfKeysDoNotMatter() => DesignSource.OpenAsync(DesignSource.Native, static (source, main) => DesignSource.OpenAsync(DesignSource.Native, async (target, targetMain) =>
    {
        const string script = "CREATE TABLE orders(id INTEGER PRIMARY KEY, code VARCHAR UNIQUE, CHECK (id > 0))";
        _ = await source.ExecuteAsync(script, CancellationToken.None);
        _ = await target.ExecuteAsync(script, CancellationToken.None);
        var stored = await target.DescribeAsync(new(CatalogKind.Table, Orders, targetMain), CancellationToken.None);
        var wanted = stored with { Columns = SqlList.Map(stored.Columns, static column => column with { Original = column.Name }), Checks = [] };
        await DesignRun.RunAsync(target, DesignSteps.Write(target.Dialect, stored, wanted, []), null, CancellationToken.None);
        var (from, to) = (Side(source, main), Side(target, targetMain));
        var comparison = await StructureComparison.ReadAsync(from, to, null, CancellationToken.None);
        await Assert.That(string.Join('\n', comparison.Differences[0].Details)).StartsWith("Add the check").And.DoesNotContain("key");
        await ApplyAsync(comparison);
        await RequireSameAsync(from, to);
        await RequireSameAsync(to, from);
    }));

    /// <summary>Verifies that a whole MySQL source means its connected database, and not the others on the server.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public async Task OtherDatabasesOfAServerAreLeftOut()
    {
        if (!Servers.IsAvailable(Servers.MySql))
        {
            return;
        }

        await DesignSource.OpenAsync(Servers.MySql, static async (session, schema) =>
        {
            var side = await CompareSide.CreateAsync(session, null, CancellationToken.None);
            await Assert.That(side.Scope?.Name).IsEqualTo(await DesignPlace.CurrentAsync(session, CancellationToken.None));
            await Assert.That(side.HasSchemas).IsEqualTo(side.Scope is null);
        });
    }

    /// <summary>Verifies that descriptions of columns move to another product.</summary>
    /// <param name="engine">Engine with the copy.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [MethodDataSource(typeof(DesignSource), nameof(DesignSource.All))]
    public async Task DescriptionsAreCopied(string engine)
    {
        (string Name, string Sql)[] servers =
        [
            (Servers.PostgreSql, "COMMENT ON COLUMN {0}.note IS 'It''s free'"),
            (Servers.SqlServer, "EXEC sp_addextendedproperty N'MS_Description', N'It''s free', N'SCHEMA', N'dbo', N'TABLE', N'orders', N'COLUMN', N'note'"),
        ];
        foreach (var server in servers)
        {
            if (!Servers.IsAvailable(server.Name))
            {
                continue;
            }

            await DesignSource.OpenAsync(server.Name, (source, sourceSchema) => DesignSource.OpenAsync(engine, async (target, schema) =>
            {
                await RunAsync(source, sourceSchema, $"CREATE TABLE {{0}}(id INTEGER PRIMARY KEY, note VARCHAR(20)); {server.Sql}", Orders);
                var (from, to) = (Side(source, sourceSchema), Side(target, schema));
                await RequireChangeAsync(from, to, DifferenceKind.Missing, 1);
                await RequireSameAsync(from, to);
                var copy = await target.DescribeAsync(new(CatalogKind.Table, Orders, schema), CancellationToken.None);
                await Assert.That(copy.Column("note")!.Comment ?? string.Empty).IsEqualTo((target.Dialect.Features & DialectFeatures.Comments) == 0 ? string.Empty : "It's free");
            }));
        }
    }

    /// <summary>Verifies that views and triggers are compared, created in their order, changed and removed.</summary>
    /// <param name="engine">Engine of both structures.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [MethodDataSource(typeof(DesignSource), nameof(DesignSource.All))]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ViewsAreCompared(string engine) => DesignSource.OpenAsync(engine, (source, sourceSchema) => DesignSource.OpenAsync(engine, async (target, targetSchema) =>
    {
        var (from, to) = (Side(source, sourceSchema), Side(target, targetSchema));
        await RunAsync(source, sourceSchema, "CREATE TABLE {0}(id INTEGER PRIMARY KEY, amount INTEGER)", Orders);
        await RunAsync(source, sourceSchema, "CREATE VIEW {0} AS SELECT id, amount FROM {1} WHERE amount > 10", LargeOrders, Orders);
        await RunAsync(source, sourceSchema, "CREATE VIEW {0} AS SELECT id FROM {1}", OrderIds, LargeOrders);
        var comparison = await StructureComparison.ReadAsync(from, to, null, CancellationToken.None);
        await Assert.That(comparison.Differences.Count).IsEqualTo(ViewCount + 1);
        await ApplyAsync(comparison);
        await RequireSameAsync(from, to);

        await RunAsync(target, targetSchema, "DROP VIEW {0}", OrderIds);
        await RunAsync(target, targetSchema, "CREATE VIEW {0} AS SELECT id FROM {1} WHERE id > 1", OrderIds, LargeOrders);
        await RunAsync(target, targetSchema, "CREATE VIEW {0} AS SELECT id FROM {1}", "b_ids", OrderIds);
        comparison = await StructureComparison.ReadAsync(from, to, null, CancellationToken.None);
        await Assert.That(Find(comparison, OrderIds).Kind).IsEqualTo(DifferenceKind.Changed);
        await Assert.That(Find(comparison, "b_ids").Kind).IsEqualTo(DifferenceKind.Extra);
        await ApplyAsync(comparison);
        await RequireSameAsync(from, to);
    }));

    /// <summary>Verifies that two tables with different names in one database are compared by what they do.</summary>
    /// <param name="engine">Engine.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [MethodDataSource(typeof(DesignSource), nameof(DesignSource.All))]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task TablesWithOtherNamesAreCompared(string engine) => DesignSource.OpenAsync(engine, static async (session, schema) =>
    {
        await RunAsync(session, schema, "CREATE TABLE {0}(id INTEGER PRIMARY KEY, amount INTEGER, code VARCHAR(20) UNIQUE, CHECK (amount > 0))", Orders);
        await RunAsync(session, schema, "CREATE TABLE {0}(id INTEGER PRIMARY KEY, amount INTEGER, code VARCHAR(20) UNIQUE, CHECK (amount > 0))", Extra);
        var place = schema is null || session.Dialect == SqlDialects.Sqlite ? null : schema;
        var (from, to) = (new CompareSide(session, new(CatalogKind.Table, Orders, place)), new CompareSide(session, new(CatalogKind.Table, Extra, place)));
        await RequireSameAsync(from, to);
        await RunAsync(session, place, "CREATE INDEX orders_amount ON {0}(amount)", Orders);
        var comparison = await StructureComparison.ReadAsync(from, to, null, CancellationToken.None);
        await Assert.That(comparison.Differences[0].Details).Count().IsEqualTo(1);
        await Assert.That(comparison.Differences[0].Details[0]).IsEqualTo("Add the index archive_amount_idx on amount");
        await ApplyAsync(comparison);
        await RequireSameAsync(from, to);
    });

    /// <summary>Verifies that a source without a type for JSON does not show the same difference again and again.</summary>
    /// <param name="engine">Engine of the second structure.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [MethodDataSource(typeof(DesignSource), nameof(DesignSource.All))]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task DocumentsAreCompared(string engine) => DesignSource.OpenAsync(DesignSource.Native, (source, main) => DesignSource.OpenAsync(engine, async (target, schema) =>
    {
        await RunAsync(source, main, "CREATE TABLE {0}(id INTEGER PRIMARY KEY, data JSON)", Orders);
        var (from, to) = (Side(source, main), Side(target, schema));
        await RequireChangeAsync(from, to, DifferenceKind.Missing, 1);
        await RequireSameAsync(from, to);
    }));

    /// <summary>Verifies that indexes on functions of text and on some of the rows are compared and created wherever an engine can have them.</summary>
    /// <param name="first">Engine with the first structure.</param>
    /// <param name="second">Engine with the second structure.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [MethodDataSource(typeof(ComparisonTests), nameof(Pairs))]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task IndexesAreCompared(string first, string second) => DesignSource.OpenAsync(DesignSource.Native, async (origin, main) =>
    {
        const string script = """
            CREATE TABLE members (id INTEGER PRIMARY KEY, name VARCHAR(40), city VARCHAR(40), closed DATE, state INTEGER);
            CREATE UNIQUE INDEX members_open ON members (lower(name), city) WHERE closed IS NULL;
            CREATE INDEX members_new ON members (trim(city), upper(name)) WHERE state = -7;
            """;
        const string members = "members";
        _ = await origin.ExecuteAsync(script, CancellationToken.None);
        await DesignSource.OpenAsync(first, (source, sourceSchema) => DesignSource.OpenAsync(second, async (target, targetSchema) =>
        {
            var start = Side(origin, main);
            var (from, to) = (Side(source, sourceSchema), Side(target, targetSchema));
            await RequireChangeAsync(start, from, DifferenceKind.Missing, 1);
            await RequireSameAsync(start, from);
            await RequireChangeAsync(from, to, DifferenceKind.Missing, 1);
            await RequireSameAsync(from, to);

            var stored = await target.DescribeAsync(new(CatalogKind.Table, members, targetSchema), CancellationToken.None);
            if (stored.Indexes.Count == 0)
            {
                // MySQL has no indexes on some of the rows, and SQL Server none on a changed text.
                await Assert.That(first is Servers.MySql or Servers.SqlServer || second is Servers.MySql or Servers.SqlServer).IsTrue();
                return;
            }

            await RunAsync(target, targetSchema, target.Dialect.Script([target.Dialect.Drop(new(CatalogKind.Index, "members_open", targetSchema) { Owner = members })]));
            await RequireChangeAsync(from, to, DifferenceKind.Changed, 1);
            await RequireSameAsync(from, to);
        }));
    });

    /// <summary>Verifies that an index for words or for ranges does not stand in for an ordinary one.</summary>
    /// <param name="engine">Engine of the second structure.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [MethodDataSource(typeof(DesignSource), nameof(DesignSource.All))]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task SpecialIndexesAreDifferent(string engine) => DesignSource.OpenAsync(DesignSource.Native, (source, main) => DesignSource.OpenAsync(engine, async (target, schema) =>
    {
        var index = target.Adapter switch
        {
            "MySQL" => "CREATE FULLTEXT INDEX words ON {0} (title)",
            "PostgreSQL" => "CREATE INDEX words ON {0} USING brin (title)",
            _ => null,
        };
        if (index is null)
        {
            return;
        }

        const string books = "books";
        foreach (var (session, scope) in new[] { (source, main), (target, schema) })
        {
            await RunAsync(session, scope, "CREATE TABLE {0}(id INTEGER PRIMARY KEY, title VARCHAR(50))", books);
        }

        _ = await source.ExecuteAsync("CREATE INDEX books_title_idx ON books (title)", CancellationToken.None);
        await RunAsync(target, schema, index, books);
        var (from, to) = (Side(source, main), Side(target, schema));
        var comparison = await StructureComparison.ReadAsync(from, to, null, CancellationToken.None);
        await Assert.That(Find(comparison, books).Kind).IsEqualTo(DifferenceKind.Changed);
        await ApplyAsync(comparison);
        await RequireSameAsync(from, to);
        await Assert.That((await target.DescribeAsync(new(CatalogKind.Table, books, schema), CancellationToken.None)).Indexes.Count).IsEqualTo(ViewCount);
    }));

    /// <summary>Verifies that a key and the columns that refer to it change their type together.</summary>
    /// <param name="engine">Engine of both structures.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [MethodDataSource(typeof(DesignSource), nameof(DesignSource.All))]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ReferencesFollowTypes(string engine) => DesignSource.OpenAsync(engine, (source, sourceSchema) => DesignSource.OpenAsync(engine, async (target, targetSchema) =>
    {
        if (source.Dialect == SqlDialects.Sqlite)
        {
            (sourceSchema, targetSchema) = (null, null);
        }

        foreach (var (session, schema, type) in ((IDataSession, string?, string)[])[(source, sourceSchema, "BIGINT"), (target, targetSchema, "INTEGER")])
        {
            await RunAsync(session, schema, $"CREATE TABLE {{0}}(code {type} NOT NULL PRIMARY KEY)", Orders);
            await RunAsync(session, schema, $"CREATE TABLE {{0}}(code {type} NOT NULL PRIMARY KEY, order_code {type}, FOREIGN KEY (order_code) REFERENCES {{1}}(code))", Extra, Orders);
        }

        await RunAsync(target, targetSchema, "INSERT INTO {0} VALUES (1)", Orders);
        await RunAsync(target, targetSchema, "INSERT INTO {0} VALUES (1, 1)", Extra);
        var (from, to) = (Side(source, sourceSchema), Side(target, targetSchema));
        await RequireChangeAsync(from, to, DifferenceKind.Changed, ReferencedTables);
        await RequireSameAsync(from, to);
    }));

    /// <summary>Verifies that missing schemas are created, and that the key of SQLite, which numbers rows always, is no difference.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task SchemasAreCreated() => DesignSource.OpenAsync(DesignSource.Native, static (source, main) => DesignSource.OpenAsync(DesignSource.Native, async (target, targetMain) =>
    {
        _ = await source.ExecuteAsync("CREATE SCHEMA sales; CREATE TABLE sales.orders(id INTEGER PRIMARY KEY); CREATE TABLE stock(id INTEGER PRIMARY KEY)", CancellationToken.None);
        var (from, to) = (Side(source, main), Side(target, targetMain));
        await RequireChangeAsync(from, to, DifferenceKind.Missing, SchemaTables);
        await RequireSameAsync(from, to);
        await DesignSource.OpenAsync(Servers.Sqlite, async (file, schema) =>
        {
            var part = new CompareSide(source, new(CatalogKind.Schema, "sales", "sales"));
            await RequireChangeAsync(part, Side(file, schema), DifferenceKind.Missing, 1);
            await RequireSameAsync(part, Side(file, schema));
        });
    }));

    /// <summary>Runs a statement with names of a schema.</summary>
    /// <param name="session">Source.</param>
    /// <param name="schema">Schema, or null.</param>
    /// <param name="format">Statement with places for the names.</param>
    /// <param name="names">Tables and views.</param>
    /// <returns>Completion of the statement.</returns>
    private static async Task RunAsync(IDataSession session, string? schema, string format, params string[] names)
    {
        var relations = Array.ConvertAll<string, object>(names, name => session.Dialect.Relation(new(CatalogKind.Table, name, schema)));
        _ = await session.ExecuteAsync(string.Format(System.Globalization.CultureInfo.InvariantCulture, format, relations), CancellationToken.None);
    }

    /// <summary>Selects what is compared. A server has other schemas, which belong to other tests.</summary>
    /// <param name="session">Source.</param>
    /// <param name="schema">Schema of the test, or null.</param>
    /// <returns>The structure.</returns>
    private static CompareSide Side(IDataSession session, string? schema) =>
        new(session, session is NativeSession || schema is null || session.Dialect == SqlDialects.Sqlite ? null : new(CatalogKind.Schema, schema, schema));

    /// <summary>Finds a table.</summary>
    /// <param name="comparison">Comparison.</param>
    /// <param name="name">Table name.</param>
    /// <returns>Its difference.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static StructureDifference Find(StructureComparison comparison, string name) =>
        comparison.Differences[DesignEdits.IndexOf(comparison.Differences, difference => difference.Item.Name == name)];

    /// <summary>Removes every difference.</summary>
    /// <param name="comparison">Comparison.</param>
    /// <returns>Completion of the script.</returns>
    private static async Task ApplyAsync(StructureComparison comparison)
    {
        var steps = await comparison.WriteAsync(comparison.Differences, CancellationToken.None);
        await DesignRun.RunAsync(comparison.Target.Session, steps, null, CancellationToken.None);
    }

    /// <summary>Compares two structures, checks the kind of the differences and removes them.</summary>
    /// <param name="source">Structure to match.</param>
    /// <param name="target">Structure to change.</param>
    /// <param name="kind">Kind of every difference.</param>
    /// <param name="count">Number of differences.</param>
    /// <returns>Completion of the check.</returns>
    private static async Task RequireChangeAsync(CompareSide source, CompareSide target, DifferenceKind kind, int count)
    {
        var comparison = await StructureComparison.ReadAsync(source, target, null, CancellationToken.None);
        await Assert.That(comparison.Differences.Count).IsEqualTo(count);
        await Assert.That(DesignEdits.IndexOf(comparison.Differences, difference => difference.Kind != kind || difference.Problem.Length != 0)).IsEqualTo(-1);
        await ApplyAsync(comparison);
    }

    /// <summary>Requires two structures without differences.</summary>
    /// <param name="source">First structure.</param>
    /// <param name="target">Second structure.</param>
    /// <returns>Completion of the check.</returns>
    private static async Task RequireSameAsync(CompareSide source, CompareSide target)
    {
        var comparison = await StructureComparison.ReadAsync(source, target, null, CancellationToken.None);
        var changed = DesignEdits.Without(comparison.Differences, static difference => difference.Kind is DifferenceKind.Same);
        var text = SqlList.Join(changed, static difference => $"{difference.Item.Name}: {string.Join("; ", difference.Details)} {difference.Problem}", "\n");
        await Assert.That(text).IsEmpty();
    }
}
