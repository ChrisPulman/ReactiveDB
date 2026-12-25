// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Native;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Tests.Data.Schema;

/// <summary>Checks that a definition lists the tables that refer to it in every kind of source.</summary>
public sealed class CatalogReferenceTests
{
    /// <summary>Table that others refer to.</summary>
    private const string Region = "region";

    /// <summary>Referring tables of a chain, nearest first.</summary>
    private const string Chain = "city, person, visit";

    /// <summary>Tables that refer to one another in a chain, where the middle one also refers to itself.</summary>
    private const string Script = """
        CREATE TABLE region (id INTEGER PRIMARY KEY, name VARCHAR(20) NOT NULL);
        CREATE TABLE city (id INTEGER PRIMARY KEY, region INTEGER NOT NULL, FOREIGN KEY (region) REFERENCES region (id));
        CREATE TABLE person (id INTEGER PRIMARY KEY, city INTEGER, parent INTEGER, FOREIGN KEY (city) REFERENCES city (id), FOREIGN KEY (parent) REFERENCES person (id));
        CREATE TABLE visit (person INTEGER NOT NULL, city INTEGER NOT NULL, PRIMARY KEY (person, city), FOREIGN KEY (person) REFERENCES person (id), FOREIGN KEY (city) REFERENCES city (id));
        CREATE TABLE other (id INTEGER PRIMARY KEY);
        """;

    /// <summary>Schema that PostgreSQL uses for new tables.</summary>
    private const string PublicSchema = "public";

    /// <summary>Schema that SQL Server uses for new tables.</summary>
    private const string DefaultSchema = "dbo";

    /// <summary>Most queries that one definition may need.</summary>
    private const int MostQueries = 24;

    /// <summary>Referring tables that fit in one query by name.</summary>
    private const int SomeTables = 30;

    /// <summary>Referring tables that are too many to name.</summary>
    private const int ManyTables = 450;

    /// <summary>ReactiveDB lists direct and indirect references, and those of other schemas.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ListsNativeReferences()
    {
        await using var session = new NativeSession(NativeStore.CreateMemory(null), "memory", "memory");
        _ = await session.ExecuteAsync($"{Script} CREATE SCHEMA app; CREATE TABLE app.region (id INTEGER PRIMARY KEY, main_region INTEGER REFERENCES main.region (id));", CancellationToken.None);
        await CheckAsync(session.Catalog, NativeReader.MainSchema, "region, city, person, visit");
        var own = await session.Catalog.DescribeAsync(new(CatalogKind.Table, Region, "app"), CancellationToken.None);
        await Assert.That(own.ReferencedBy).IsEmpty();
    }

    /// <summary>SQLite lists direct and indirect references, and finds the key that a reference leaves out.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ListsSqliteReferences()
    {
        using var directory = new TemporaryDirectory();
        var text = ProviderText.Sqlite(directory.File("references.db"), true);
        await using var session = new ProviderSession(ProviderDialect.Sqlite, text, "sample", "sample");
        const string implied = "CREATE TABLE pair (a INTEGER, b INTEGER, PRIMARY KEY (b, a)); CREATE TABLE short (b INTEGER, a INTEGER, FOREIGN KEY (b, a) REFERENCES PAIR);";
        _ = await session.ExecuteAsync($"{Script} {implied}", CancellationToken.None);
        await CheckAsync(session.Catalog, null, Chain);
        var pair = await session.Catalog.DescribeAsync(new(CatalogKind.Table, "pair"), CancellationToken.None);
        await Assert.That(string.Join(", ", pair.ReferencedBy[0].ForeignKeys[0].TargetColumns)).IsEqualTo("b, a");
    }

    /// <summary>PostgreSQL lists direct and indirect references.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ListsPostgreSqlReferences()
    {
        await using var server = await CatalogServer.OpenPostgreSqlAsync(Script);
        if (server is not null)
        {
            await CheckAsync(server.Session.Catalog, PublicSchema, Chain);
        }
    }

    /// <summary>PostgreSQL tells names apart that differ only in their capital letters.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task KeepsPostgreSqlNamesApart()
    {
        const string script = """
            CREATE TABLE item (id INTEGER PRIMARY KEY); CREATE TABLE "Item" (id INTEGER PRIMARY KEY);
            CREATE TABLE low (item INTEGER REFERENCES item (id)); CREATE TABLE high (item INTEGER REFERENCES "Item" (id));
            """;
        await using var server = await CatalogServer.OpenPostgreSqlAsync(script);
        if (server is null)
        {
            return;
        }

        foreach (var (name, expected) in ((string Name, string Expected)[])[("item", "low"), ("Item", "high")])
        {
            var table = await server.Session.Catalog.DescribeAsync(new(CatalogKind.Table, name, PublicSchema), CancellationToken.None);
            await Assert.That(SqlList.Join(table.ReferencedBy, static other => other.Item.Name)).IsEqualTo(expected);
        }
    }

    /// <summary>MySQL lists direct and indirect references.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ListsMySqlReferences()
    {
        await using var server = await CatalogServer.OpenMySqlAsync(Script);
        if (server is not null)
        {
            await CheckAsync(server.Session.Catalog, server.Name, Chain);
        }
    }

    /// <summary>SQL Server lists direct and indirect references, and those of other schemas.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ListsSqlServerReferences()
    {
        const string other = """
            GO
            CREATE SCHEMA app
            GO
            CREATE TABLE app.region (id INTEGER PRIMARY KEY, main_region INTEGER REFERENCES dbo.region (id));
            """;
        await using var server = await CatalogServer.OpenSqlServerAsync($"{Script}\n{other}");
        if (server is null)
        {
            return;
        }

        await CheckAsync(server.Session.Catalog, DefaultSchema, "region, city, person, visit");
        var own = await server.Session.Catalog.DescribeAsync(new(CatalogKind.Table, Region, "app"), CancellationToken.None);
        await Assert.That(own.ReferencedBy).IsEmpty();
    }

    /// <summary>The number of queries does not grow with the number of references.</summary>
    /// <param name="count">Referring tables.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(SomeTables)]
    [Arguments(ManyTables)]
    public async Task RunsConstantQueries(int count)
    {
        var script = new StringBuilder("CREATE TABLE region (id INTEGER PRIMARY KEY);");
        for (var number = 0; number < count; number++)
        {
            _ = script.Append(CultureInfo.InvariantCulture, $"CREATE TABLE t{number} (id INTEGER PRIMARY KEY, region INTEGER, FOREIGN KEY (region) REFERENCES region (id));");
        }

        var database = new Database();
        _ = await database.ExecuteBatchAsync(script.ToString(), CancellationToken.None);
        var native = new CountingQuery((sql, _, token) => database.Current.QuerySql(sql, token));
        await CheckCountAsync(NativeCatalog.Create(() => [new(null, false, native.RunAsync)]), new(CatalogKind.Table, Region, NativeReader.MainSchema), native, count);

        using var directory = new TemporaryDirectory();
        var file = ProviderText.Sqlite(directory.File("many.db"), true);
        var connected = ProviderDialect.Sqlite.Connect(file);
        _ = await connected.ExecuteSqlAsync($"BEGIN; {script} COMMIT;", null, CancellationToken.None);
        var sqlite = new CountingQuery(CatalogRecord.From(connected));
        await CheckCountAsync(SqliteCatalog.Create(sqlite.RunAsync), new(CatalogKind.Table, Region), sqlite, count);
        await ProviderConnection.ClearPoolAsync(ProviderDialect.Sqlite, file);
        await using var postgreSql = await CatalogServer.OpenPostgreSqlAsync(script.ToString());
        if (postgreSql is not null)
        {
            var query = new CountingQuery(CatalogRecord.From(postgreSql.Session.Database));
            await CheckCountAsync(PostgreSqlCatalog.Create(query.RunAsync), new(CatalogKind.Table, Region, PublicSchema), query, count);
        }

        await using var mySql = await CatalogServer.OpenMySqlAsync(script.ToString());
        if (mySql is not null)
        {
            var query = new CountingQuery(CatalogRecord.From(mySql.Session.Database));
            await CheckCountAsync(MySqlCatalog.Create(query.RunAsync), new(CatalogKind.Table, Region, mySql.Name), query, count);
        }

        await using var sqlServer = await CatalogServer.OpenSqlServerAsync(script.ToString());
        if (sqlServer is not null)
        {
            var query = new CountingQuery(CatalogRecord.From(sqlServer.Session.Database));
            await CheckCountAsync(SqlServerCatalog.Create(query.RunAsync), new(CatalogKind.Table, Region, DefaultSchema), query, count);
        }
    }

    /// <summary>SQL Server binds the name of every referring table.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task BindsSqlServerNames()
    {
        var recording = new RecordingQuery(string.Empty);
        var catalog = SqlServerCatalog.Create((sql, parameters, token) => recording.RunAsync(sql, parameters, token).Concat(Rows(sql, parameters).ToAsyncEnumerable()));
        var table = await catalog.DescribeAsync(new(CatalogKind.Table, Region, "dbo"), CancellationToken.None);
        await Assert.That(CatalogText.Items(SqlList.Map(table.ReferencedBy, static other => other.Item))).IsEqualTo("Table sales.city");
        await Assert.That(recording.Missing).IsEmpty();
        await Assert.That(recording.Statements[^1]).Contains("s.name = @schema AND (s.name = @s0 AND t.name = @t0)");
    }

    /// <summary>Answers the queries for a table, for references and for the referring table.</summary>
    /// <param name="sql">Statement.</param>
    /// <param name="parameters">Its values.</param>
    /// <returns>The rows.</returns>
    private static IEnumerable<IReadOnlyDictionary<string, object?>> Rows(string sql, IReadOnlyDictionary<string, object?>? parameters)
    {
        if (sql.Contains("AS ref_table FROM", StringComparison.Ordinal))
        {
            yield return new Dictionary<string, object?> { ["schema_name"] = "sales", ["table_name"] = "city", ["ref_schema"] = "dbo", ["ref_table"] = Region };
        }

        if (sql.Contains("AS bytes", StringComparison.Ordinal))
        {
            var isFirst = parameters!.ContainsKey("@name");
            yield return new Dictionary<string, object?> { ["schema_name"] = isFirst ? "dbo" : parameters["@s0"], ["table_name"] = isFirst ? Region : parameters["@t0"], ["type"] = "TABLE" };
        }
    }

    /// <summary>Checks the references of the first table and of one without any.</summary>
    /// <param name="catalog">Catalog.</param>
    /// <param name="schema">Schema, or null.</param>
    /// <param name="expected">Expected names, nearest first.</param>
    /// <returns>Completion of the checks.</returns>
    private static async Task CheckAsync(ISchemaCatalog catalog, string? schema, string expected)
    {
        var table = await catalog.DescribeAsync(new(CatalogKind.Table, Region, schema), CancellationToken.None);
        await Assert.That(string.Join(", ", SqlList.Map(table.ReferencedBy, static other => other.Item.Name))).IsEqualTo(expected);
        foreach (var other in table.ReferencedBy)
        {
            // Everything that a rebuild needs is there, and what the table itself has when it is read alone.
            var alone = await catalog.DescribeAsync(other.Item, CancellationToken.None);
            await Assert.That(CatalogText.Describe(other)).IsEqualTo(CatalogText.Describe(alone));
            await Assert.That(other.ReferencedBy).IsEmpty();
        }

        await Assert.That((await catalog.DescribeAsync(new(CatalogKind.Table, "other", schema), CancellationToken.None)).ReferencedBy).IsEmpty();
        await Assert.That((await catalog.DescribeAsync(new(CatalogKind.Table, "visit", schema), CancellationToken.None)).ReferencedBy).IsEmpty();
    }

    /// <summary>Checks the number of references and queries.</summary>
    /// <param name="catalog">Catalog.</param>
    /// <param name="table">Table that others refer to.</param>
    /// <param name="query">Counts the queries.</param>
    /// <param name="count">Expected references.</param>
    /// <returns>Completion of the checks.</returns>
    private static async Task CheckCountAsync(SchemaCatalog catalog, CatalogItem table, CountingQuery query, int count)
    {
        await Assert.That((await catalog.DescribeAsync(table, CancellationToken.None)).ReferencedBy.Count).IsEqualTo(count);
        await Assert.That(query.Count).IsLessThanOrEqualTo(MostQueries);
    }
}
