// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;

namespace ReactiveDB.Tests;

/// <summary>Checks that macros, full-text indexes and foreign keys that form a cycle survive an export and import.</summary>
public sealed class SqlExportObjectTests
{
    /// <summary>Export statement.</summary>
    private const string Export = "EXPORT DATABASE 'out' (FORMAT json)";

    /// <summary>Import statement.</summary>
    private const string Import = "IMPORT DATABASE 'out'";

    /// <summary>Manifest of the export.</summary>
    private const string Manifest = "out/manifest.json";

    /// <summary>Manifest version for these objects.</summary>
    private const int CatalogVersion = 5;

    /// <summary>Macros in another schema, used by a view of that schema.</summary>
    private const string OtherSchema = """
        CREATE SCHEMA sales;
        CREATE TABLE sales.t (i INTEGER);
        INSERT INTO sales.t VALUES (4);
        CREATE MACRO sales.first_row() AS TABLE SELECT i FROM sales.t;
        CREATE MACRO sales.plus(x) AS x + 1;
        CREATE VIEW sales.v AS SELECT sales.plus(i) AS i FROM sales.first_row()
        """;

    /// <summary>Two tables that reference each other, one that references itself and one that only references the cycle.</summary>
    private const string Cycle = """
        CREATE TABLE team (id INTEGER PRIMARY KEY, code VARCHAR DEFAULT 'it''s' UNIQUE, lead INTEGER);
        CREATE TABLE person (id INTEGER PRIMARY KEY, team INTEGER NOT NULL REFERENCES team(id), code VARCHAR REFERENCES team(code), boss INTEGER REFERENCES person(id));
        CREATE TABLE badge (id INTEGER PRIMARY KEY, person INTEGER REFERENCES person(id));
        INSERT INTO team VALUES (1, 'a', NULL), (2, 'b', NULL);
        INSERT INTO person VALUES (10, 1, 'a', NULL), (11, 2, 'b', 10);
        INSERT INTO badge VALUES (5, 11);
        ALTER TABLE team ADD FOREIGN KEY (lead) REFERENCES person(id);
        UPDATE team SET lead = 11 WHERE id = 1
        """;

    /// <summary>Every kind of macro works in the copy, also after the copy is exported again.</summary>
    /// <param name="setup">Catalog.</param>
    /// <param name="query">Query that needs the macros.</param>
    /// <param name="expected">Rows.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("CREATE MACRO twice(x) AS x * 2", "SELECT twice(21) AS v", "42")]
    [Arguments("CREATE MACRO rate(x, y := 10, z := 'a;b') AS concat(x * y, z)", "SELECT rate(2) AS v UNION ALL SELECT rate(2, z := 'c')", "20a;b,20c")]
    [Arguments("CREATE MACRO outer_one(x) AS zinner(x) + 1; CREATE MACRO zinner(x) AS x * 3", "SELECT outer_one(2) AS v", "7")]
    [Arguments("CREATE MACRO area(a) AS a * a, (a, b) AS a * b", "SELECT area(3) AS v UNION ALL SELECT area(3, 4)", "9,12")]
    [Arguments("CREATE TABLE t (i INTEGER); INSERT INTO t VALUES (1), (2), (3); CREATE MACRO above(n := 1) AS TABLE SELECT i FROM t WHERE i > n", "SELECT i FROM above() ORDER BY i", "2,3")]
    [Arguments("CREATE MACRO half(x) AS x // 2; CREATE VIEW a AS SELECT half(9) AS v", "SELECT v FROM a", "4")]
    [Arguments(OtherSchema, "SELECT i + sales.plus(0) AS i FROM sales.v", "6")]
    [Arguments("CREATE TABLE \"a b\" (\"c d\" INTEGER); INSERT INTO \"a b\" VALUES (8); CREATE MACRO \"rows\"() AS TABLE SELECT \"c d\" FROM \"a b\"", "SELECT \"c d\" FROM \"rows\"()", "8")]
    [Arguments("CREATE SCHEMA \"tools\"; CREATE MACRO \"tools\".plus(x) AS x + 1", "SELECT tools.plus(1) AS v", "2")]
    [Arguments("CREATE TYPE mood AS ENUM ('low', 'high'); CREATE MACRO feel(x mood) AS x", "SELECT feel('high') AS v", "high")]
    public async Task MacrosSurvive(string setup, string query, string expected)
    {
        using var root = new TransferRoot();
        await SqlCatalogTestHelpers.SetupAsync(root.Database, setup);
        var copy = await CopyAsync(root);
        await Assert.That(await SqlCatalogTestHelpers.ReadAsync(root.Database.Current, query)).IsEqualTo(expected);
        await Assert.That(await SqlCatalogTestHelpers.ReadAsync(copy.Current, query)).IsEqualTo(expected);
        await CheckAgainAsync(root, copy);
    }

    /// <summary>A temporary macro belongs to the session, so it is not exported and needs no newer manifest.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task TemporaryMacrosStayInTheSession()
    {
        using var root = new TransferRoot();
        await SqlCatalogTestHelpers.SetupAsync(root.Database, "CREATE TABLE kept (id INTEGER); CREATE TEMP MACRO twice(x) AS x * 2");
        _ = await root.ExecuteAsync(Export);
        await Assert.That(await VersionAsync(root)).IsEqualTo(1);
    }

    /// <summary>A macro and its privilege are imported together.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task MacroPrivilegesSurvive()
    {
        using var root = new TransferRoot();
        foreach (var statement in new[] { "CREATE MACRO twice(x) AS x * 2", "CREATE ROLE reader", "GRANT EXECUTE ON MACRO twice TO reader" })
        {
            _ = await root.ExecuteAsync(statement);
        }

        var copy = await CopyAsync(root);
        await Assert.That(copy.Current.Definitions.Security.IsEmpty).IsFalse();
        await CheckAgainAsync(root, copy);
    }

    /// <summary>A full-text index finds the same documents with the same scores, and follows later changes.</summary>
    /// <param name="setup">Index creation.</param>
    /// <param name="search">Search text.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("PRAGMA create_fts_index('docs', 'id', 'title', 'body')", "cats")]
    [Arguments("PRAGMA create_fts_index('docs', 'id', '*')", "running")]
    [Arguments("PRAGMA create_fts_index('docs', 'id', 'body', lower=0, strip_accents=0)", "Café")]
    [Arguments("PRAGMA create_fts_index('docs', 'id', 'body', stemmer='porter', stopwords='the a')", "cat")]
    [Arguments("CREATE TABLE words (word VARCHAR); INSERT INTO words VALUES ('none'); PRAGMA create_fts_index('docs', 'id', 'body', stopwords_table='words')", "none")]
    public async Task FullTextIndexesSurvive(string setup, string search)
    {
        using var root = new TransferRoot();
        await SqlCatalogTestHelpers.SetupAsync(
            root.Database,
            "CREATE TABLE docs (id INTEGER PRIMARY KEY, title VARCHAR, body VARCHAR); "
            + "INSERT INTO docs VALUES (1, 'cats', 'The cats are running'), (2, 'Café', 'A cat runs to the Café'), (3, 'none', 'none'); "
            + $"{setup}; "
            + $"CREATE VIEW found AS SELECT id, fts_main_docs.match_bm25(id, '{search}') AS score FROM docs");
        const string query = "SELECT id, score FROM found ORDER BY id";
        var copy = await CopyAsync(root);
        var expected = await TransferRoot.RowsAsync(root.Database.Current, query);
        await Assert.That(await TransferRoot.RowsAsync(copy.Current, query)).IsEquivalentTo(expected);
        await CheckAgainAsync(root, copy);
        foreach (var database in new[] { root.Database, copy })
        {
            _ = await database.ExecuteSqlAsync($"INSERT INTO docs VALUES (4, '{search}', '{search} {search}')", CancellationToken.None);
        }

        await Assert.That(await TransferRoot.RowsAsync(copy.Current, query)).IsEquivalentTo(await TransferRoot.RowsAsync(root.Database.Current, query));
    }

    /// <summary>A renamed table can have a name that needs quotes, and keeps its index in the copy.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task RenamedTablesKeepTheirIndex()
    {
        using var root = new TransferRoot();
        await SqlCatalogTestHelpers.SetupAsync(
            root.Database,
            "CREATE TABLE docs (id INTEGER PRIMARY KEY, body VARCHAR); PRAGMA create_fts_index('docs', 'id', 'body'); "
            + "ALTER TABLE docs RENAME TO \"my docs\"; INSERT INTO \"my docs\" VALUES (1, 'fox')");
        var copy = await CopyAsync(root);
        var table = (SqlTable)copy.Current.Tables[SqlQuotedNames.Encode("my docs")];
        await Assert.That(table.FullText!.Key).IsEqualTo("id");
        await Assert.That(table.FullTextIndex).IsNotNull();
        await CheckAgainAsync(root, copy);
    }

    /// <summary>Tables whose foreign keys form a cycle keep their rows and their keys.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task CyclesSurvive()
    {
        using var root = new TransferRoot();
        await SqlCatalogTestHelpers.SetupAsync(root.Database, Cycle);
        var copy = await CopyAsync(root);
        var script = await File.ReadAllTextAsync(root.Combine("out/load.sql"));
        await Assert.That(script).EndsWith("ALTER TABLE person ADD FOREIGN KEY (team) REFERENCES team (id);\nALTER TABLE person ADD FOREIGN KEY (code) REFERENCES team (code);\n");
        foreach (var query in new[] { "SELECT * FROM team ORDER BY id", "SELECT * FROM person ORDER BY id", "SELECT * FROM badge" })
        {
            await Assert.That(await TransferRoot.RowsAsync(copy.Current, query)).IsEquivalentTo(await TransferRoot.RowsAsync(root.Database.Current, query));
        }

        await Assert.That(copy.Current.Relations.Length).IsEqualTo(root.Database.Current.Relations.Length);
        string[] refused =
        [
            "INSERT INTO person VALUES (12, 9, 'a', NULL)", "INSERT INTO person VALUES (12, 1, 'z', NULL)", "UPDATE team SET lead = 99",
            "DELETE FROM person WHERE id = 11", "UPDATE person SET boss = 99",
        ];
        foreach (var statement in refused)
        {
            await Assert.That(async () => await copy.ExecuteSqlAsync(statement, CancellationToken.None)).Throws<InvalidOperationException>();
        }

        _ = await copy.ExecuteSqlAsync("INSERT INTO team (id) VALUES (3)", CancellationToken.None);
        await Assert.That(await SqlCatalogTestHelpers.ReadAsync(copy.Current, "SELECT code FROM team WHERE id = 3")).IsEqualTo("it's");
    }

    /// <summary>The scripts of an export create the same database without the manifest.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ScriptsCreateTheSameDatabase()
    {
        using var root = new TransferRoot();
        await SqlCatalogTestHelpers.SetupAsync(root.Database, $"CREATE MACRO twice(x) AS x * 2; {Cycle}; PRAGMA create_fts_index('team', 'id', 'code')");
        _ = await root.ExecuteAsync(Export);
        var copy = root.Create();
        await SqlCatalogTestHelpers.SetupAsync(copy, await File.ReadAllTextAsync(root.Combine("out/schema.sql")));
        await SqlCatalogTestHelpers.SetupAsync(copy, (await File.ReadAllTextAsync(root.Combine("out/load.sql"))).Replace("FROM '", "FROM 'out/", StringComparison.Ordinal));
        const string query = "SELECT twice(lead) AS v FROM team WHERE fts_main_team.match_bm25(id, 'a') IS NOT NULL";
        await Assert.That(await SqlCatalogTestHelpers.ReadAsync(copy.Current, query)).IsEqualTo("22");
        await Assert.That(copy.Current.Relations.Length).IsEqualTo(root.Database.Current.Relations.Length);
    }

    /// <summary>A cycle can use several columns, other schemas and names that need quotes.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task CyclesKeepWrittenNames()
    {
        using var root = new TransferRoot();
        await SqlCatalogTestHelpers.SetupAsync(
            root.Database,
            """
            CREATE SCHEMA s;
            CREATE TABLE s.a (x INTEGER, "y y" INTEGER, PRIMARY KEY (x, "y y"));
            CREATE TABLE "it's; b" (x INTEGER, "y y" INTEGER, PRIMARY KEY (x, "y y"), FOREIGN KEY ("y y", x) REFERENCES s.a ("y y", x));
            CREATE TABLE s.c (x INTEGER, "y y" INTEGER, PRIMARY KEY (x, "y y"), FOREIGN KEY (x, "y y") REFERENCES "it's; b");
            ALTER TABLE s.a ADD FOREIGN KEY (x, "y y") REFERENCES s.c;
            CREATE TABLE a_first (x INTEGER, y INTEGER, FOREIGN KEY (x, y) REFERENCES s.a)
            """);
        var copy = await CopyAsync(root);
        await Assert.That(copy.Current.Relations.Length).IsEqualTo(root.Database.Current.Relations.Length);
        await Assert.That(await File.ReadAllTextAsync(root.Combine("out/schema.sql"))).Contains("CREATE TABLE a_first (x INTEGER, y INTEGER, FOREIGN KEY (x, y) REFERENCES s.a)");
        await Assert.That(async () => await copy.ExecuteSqlAsync("INSERT INTO \"it's; b\" VALUES (1, 2)", CancellationToken.None)).Throws<InvalidOperationException>();
        await CheckAgainAsync(root, copy);
    }

    /// <summary>The objects are durable in a database file.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ImportedObjectsAreRecovered()
    {
        using var root = new TransferRoot();
        await SqlCatalogTestHelpers.SetupAsync(root.Database, $"{Cycle}; CREATE MACRO twice(x) AS x * 2; PRAGMA create_fts_index('team', 'id', 'code')");
        _ = await root.ExecuteAsync(Export);
        var path = root.Combine("copy.dbrx");
        await using (var file = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
        {
            file.FileTransferRoot = root.Path;
            _ = await file.ExecuteSqlAsync(Import, CancellationToken.None);
        }

        await using var reopened = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
        await Assert.That(await SqlCatalogTestHelpers.ReadAsync(reopened.Current, "SELECT twice(lead) AS v FROM team WHERE fts_main_team.match_bm25(id, 'a') IS NOT NULL")).IsEqualTo("22");
        await Assert.That(async () => await reopened.ExecuteSqlAsync("DELETE FROM person WHERE id = 11", CancellationToken.None)).Throws<InvalidOperationException>();
    }

    /// <summary>The export and the import do not depend on the current schema of the session.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task CurrentSchemaIsIgnored()
    {
        using var root = new TransferRoot();
        await SqlCatalogTestHelpers.SetupAsync(
            root.Database,
            $"{Cycle}; CREATE MACRO twice(x) AS x * 2; CREATE VIEW v AS SELECT twice(id) AS i FROM badge; PRAGMA create_fts_index('team', 'id', 'code'); "
            + "CREATE SCHEMA other; CREATE TABLE other.badge (id INTEGER, person INTEGER); INSERT INTO other.badge VALUES (6, NULL); USE other");
        _ = await root.ExecuteAsync(Export);
        var copy = root.Create();
        await SqlCatalogTestHelpers.SetupAsync(copy, "CREATE SCHEMA other; USE other");
        _ = await copy.ExecuteSqlAsync(Import, CancellationToken.None);
        await Assert.That(await SqlCatalogTestHelpers.ReadAsync(copy.Current, "SELECT main.twice(i) AS i FROM main.v")).IsEqualTo("20");
        await Assert.That(await SqlCatalogTestHelpers.ReadAsync(copy.Current, "SELECT id FROM badge")).IsEqualTo("6");
        _ = await copy.ExecuteSqlAsync("CREATE TABLE own (id INTEGER)", CancellationToken.None);
        await Assert.That(await SqlCatalogTestHelpers.ReadAsync(copy.Current, "SELECT count(*) AS n FROM other.own")).IsEqualTo("0");
    }

    /// <summary>Rows that break a key of the cycle stop the import, and nothing of it stays.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task RowsAreCheckedAfterTheyAreLoaded()
    {
        using var root = new TransferRoot();
        await SqlCatalogTestHelpers.SetupAsync(root.Database, Cycle);
        _ = await root.ExecuteAsync(Export);
        var rows = root.Combine("out/person.json");
        var text = await File.ReadAllTextAsync(rows);
        await File.WriteAllTextAsync(rows, text.Replace("\"team\":2", "\"team\":7", StringComparison.Ordinal));
        await Assert.That(await File.ReadAllTextAsync(rows)).IsNotEqualTo(text);
        var copy = root.Create();
        await Assert.That(async () => await copy.ExecuteSqlAsync(Import, CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(copy.Current.Version).IsEqualTo(0L);
    }

    /// <summary>Only the newest manifest version can hold these objects, and it holds no other statements.</summary>
    /// <param name="before">Manifest text.</param>
    /// <param name="after">Replacement.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("\"version\": 5", "\"version\": 1")]
    [Arguments("\"version\": 5", "\"version\": 6")]
    [Arguments("CREATE MACRO twice", "CREATE OR REPLACE MACRO twice")]
    [Arguments("CREATE MACRO twice", "CREATE TEMP MACRO twice")]
    [Arguments("PRAGMA create_fts_index(", "PRAGMA drop_fts_index(")]
    [Arguments("ALTER TABLE person ADD FOREIGN KEY (team)", "ALTER TABLE person DROP COLUMN boss, ADD FOREIGN KEY (team)")]
    [Arguments("ALTER TABLE person ADD FOREIGN KEY (team)", "DROP TABLE person; ALTER TABLE person ADD FOREIGN KEY (team)")]
    [Arguments("\"constraints\": [", "\"constraints\": 7, \"others\": [")]
    public async Task ChangedManifestsAreRejected(string before, string after)
    {
        using var root = new TransferRoot();
        await SqlCatalogTestHelpers.SetupAsync(root.Database, $"{Cycle}; CREATE MACRO twice(x) AS x * 2; PRAGMA create_fts_index('team', 'id', 'code')");
        _ = await root.ExecuteAsync(Export);
        await ReplaceAsync(root, before, after);
        var copy = root.Create();
        await Assert.That(async () => await copy.ExecuteSqlAsync(Import, CancellationToken.None)).Throws<InvalidDataException>();
        await Assert.That(copy.Current.Version).IsEqualTo(0L);
    }

    /// <summary>An older manifest cannot hold the keys of a cycle or a macro.</summary>
    /// <param name="before">Manifest text.</param>
    /// <param name="after">Replacement.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("\"sequences\": []", "\"sequences\": [], \"constraints\": []")]
    [Arguments("\"schema\": [", "\"schema\": [\"CREATE MACRO m() AS 1\",")]
    public async Task OlderManifestsKeepTheirRules(string before, string after)
    {
        using var root = new TransferRoot();
        _ = await root.ExecuteAsync("CREATE TABLE t (id INTEGER)");
        _ = await root.ExecuteAsync(Export);
        await Assert.That(await VersionAsync(root)).IsEqualTo(1);
        await ReplaceAsync(root, before, after);
        await Assert.That(async () => await root.Create().ExecuteSqlAsync(Import, CancellationToken.None)).Throws<InvalidDataException>();
    }

    /// <summary>Exports a database with the newest manifest version and imports it into an empty one.</summary>
    /// <param name="root">Owner of the database.</param>
    /// <returns>The copy.</returns>
    private static async Task<Database> CopyAsync(TransferRoot root)
    {
        _ = await root.ExecuteAsync(Export);
        await Assert.That(await VersionAsync(root)).IsEqualTo(CatalogVersion);
        var copy = root.Create();
        _ = await copy.ExecuteSqlAsync(Import, CancellationToken.None);
        return copy;
    }

    /// <summary>Checks that an export of the copy has the same definitions as the first export.</summary>
    /// <param name="root">Owner of the first export.</param>
    /// <param name="copy">Imported database.</param>
    /// <returns>Completion.</returns>
    private static async Task CheckAgainAsync(TransferRoot root, Database copy)
    {
        _ = await copy.ExecuteSqlAsync("EXPORT DATABASE 'again' (FORMAT json)", CancellationToken.None);
        foreach (var file in new[] { "schema.sql", "load.sql", "manifest.json" })
        {
            await Assert.That(await File.ReadAllTextAsync(root.Combine($"again/{file}"))).IsEqualTo(await File.ReadAllTextAsync(root.Combine($"out/{file}")));
        }
    }

    /// <summary>Changes the manifest.</summary>
    /// <param name="root">Owner of the export.</param>
    /// <param name="before">Manifest text.</param>
    /// <param name="after">Replacement.</param>
    /// <returns>Completion.</returns>
    private static async Task ReplaceAsync(TransferRoot root, string before, string after)
    {
        var path = root.Combine(Manifest);
        var text = await File.ReadAllTextAsync(path);
        await Assert.That(text).Contains(before);
        await File.WriteAllTextAsync(path, text.Replace(before, after, StringComparison.Ordinal));
    }

    /// <summary>Reads the version of the manifest.</summary>
    /// <param name="root">Owner of the export.</param>
    /// <returns>Version.</returns>
    private static async Task<int> VersionAsync(TransferRoot root)
    {
        using var document = JsonDocument.Parse(await File.ReadAllTextAsync(root.Combine(Manifest)));
        return document.RootElement.GetProperty("version").GetInt32();
    }
}
