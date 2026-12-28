// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks refused exports, manifests of earlier versions and imports that fail half way.</summary>
public sealed class SqlExportFailureTests
{
    /// <summary>Export statement.</summary>
    private const string Export = "EXPORT DATABASE 'out' (FORMAT json)";

    /// <summary>Import statement.</summary>
    private const string Import = "IMPORT DATABASE 'out'";

    /// <summary>Manifest of the export.</summary>
    private const string Manifest = "out/manifest.json";

    /// <summary>Names of the relations in every schema.</summary>
    private const string Names = "SELECT concat(table_schema, '.', table_name) AS name FROM information_schema.tables ORDER BY name";

    /// <summary>Role with a right in the manifest of version 4.</summary>
    private const string Roles =
        ", \"security\": [2, [\"reader\"], [], [[\"local_owner\", \"reader\", 2, \"t\", \"b8ca1105-348d-411e-bf97-817d8090560d\", 2, false]], []]";

    /// <summary>A view that no longer fits its sources is named instead of failing the later import.</summary>
    /// <param name="setup">Catalog.</param>
    /// <param name="view">View in the message.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("CREATE TABLE t (a INTEGER); CREATE VIEW v AS SELECT * FROM t; CREATE VIEW w AS SELECT * FROM v; ALTER TABLE t ADD COLUMN b INTEGER", "'v'")]
    [Arguments("CREATE TABLE t (a INTEGER); CREATE VIEW v AS SELECT * FROM t; ALTER TABLE t RENAME COLUMN a TO b", "'v'")]
    [Arguments(
        "CREATE SCHEMA s; CREATE TABLE t (k VARCHAR, n INTEGER); CREATE VIEW s.p AS PIVOT t ON k USING sum(n); CREATE VIEW a AS SELECT * FROM s.p; "
        + "INSERT INTO t VALUES ('x', 1)",
        "'s.p'")]
    public async Task BrokenViewsAreNamed(string setup, string view)
    {
        using var root = new TransferRoot();
        await SqlCatalogTestHelpers.SetupAsync(root.Database, setup);
        var error = await Assert.That(async () => await root.ExecuteAsync(Export)).Throws<NotSupportedException>();
        await Assert.That(error!.Message).Contains($"the view {view}");
        await Assert.That(Directory.GetFileSystemEntries(root.Path)).IsEmpty();
    }

    /// <summary>Every error of a view that cannot be bound names the view, and keeps its cause.</summary>
    /// <param name="cause">Error of the binder.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments(typeof(FormatException))]
    [Arguments(typeof(KeyNotFoundException))]
    [Arguments(typeof(InvalidOperationException))]
    [Arguments(typeof(ArgumentException))]
    public async Task BindingErrorsNameTheView(Type cause)
    {
        var failure = (Exception)Activator.CreateInstance(cause)!;
        var error = await Assert.That(async () => await SqlExportPlan.DescribeViewAsync("v", new("SELECT 1 AS n", ["n"]), _ => throw failure)).Throws<NotSupportedException>();
        await Assert.That(error!.InnerException).IsSameReferenceAs(failure);
        await Assert.That(error.Message).Contains("the view 'v'");
    }

    /// <summary>Errors that say nothing about the view, such as cancellation, are not changed.</summary>
    /// <param name="cause">Error while the view is read.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments(typeof(OperationCanceledException))]
    [Arguments(typeof(IOException))]
    public async Task OtherErrorsAreKept(Type cause)
    {
        var failure = (Exception)Activator.CreateInstance(cause)!;
        var error = await Assert.That(async () => await SqlExportPlan.DescribeViewAsync("v", new("SELECT 1 AS n", ["n"]), _ => throw failure)).ThrowsException();
        await Assert.That(error).IsSameReferenceAs(failure);
    }

    /// <summary>Definitions that a manifest cannot hold are refused by the export and not by the import.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task OversizedManifestIsNotPublished()
    {
        const int length = 3_000_000;
        using var root = new TransferRoot();
        _ = await root.ExecuteAsync($"CREATE MACRO large() AS '{new string('<', length)}'");
        await Assert.That(async () => await root.ExecuteAsync(Export)).Throws<NotSupportedException>();
        await Assert.That(Directory.GetFileSystemEntries(root.Path)).IsEmpty();
    }

    /// <summary>Folders of every earlier manifest version can still be read.</summary>
    /// <param name="version">Manifest version.</param>
    /// <param name="schema">Statements in JSON.</param>
    /// <param name="table">Table in the manifest.</param>
    /// <param name="more">Further properties.</param>
    /// <param name="query">Query for the only row.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments(1, "\"CREATE TABLE t (id INTEGER)\", \"CREATE VIEW v AS SELECT id FROM t\"", "t", "", "SELECT id FROM v")]
    [Arguments(
        1,
        "\"CREATE TABLE sales\u2040t (id INTEGER)\", \"CREATE TABLE sales\u2040u (id INTEGER)\", "
        + "\"CREATE VIEW other\u2040v AS SELECT id FROM sales\u2040t\"",
        "sales\u2040t",
        "",
        "SELECT id FROM other.v")]
    [Arguments(2, "\"CREATE TYPE number AS INTEGER\", \"CREATE TABLE t (id number)\"", "t", "", "SELECT id FROM t")]
    [Arguments(3, "\"CREATE SCHEMA IF NOT EXISTS sales\", \"CREATE TABLE sales.\\\"a b\\\" (id INTEGER)\"", "sales\u2040_\u02BAa\u02BA0020b", "", "SELECT id FROM sales.\"a b\"")]
    [Arguments(4, "\"CREATE TABLE t (id INTEGER)\"", "t", Roles, "SELECT id FROM t")]
    public async Task EarlierVersionsAreRead(int version, string schema, string table, string more, string query)
    {
        using var root = new TransferRoot();
        _ = Directory.CreateDirectory(root.Combine("out"));
        var tables = $"{{\"name\": \"{table}\", \"file\": \"{table}.csv\"}}";
        if (schema.Contains("\u2040u", StringComparison.Ordinal))
        {
            tables += ", {\"name\": \"sales\u2040u\", \"file\": \"sales\u2040u.csv\"}";
            await File.WriteAllTextAsync(root.Combine("out/sales\u2040u.csv"), "id\n");
        }

        await File.WriteAllTextAsync(root.Combine($"out/{table}.csv"), "id\n7\n");
        await File.WriteAllTextAsync(
            root.Combine(Manifest),
            $"{{\"format\": \"ReactiveDB export\", \"version\": {version}, \"data\": \"csv\", \"schema\": [{schema}], \"tables\": [{tables}], \"sequences\": []{more}}}");
        await Assert.That(await root.ExecuteAsync(Import)).IsEqualTo(1);
        await Assert.That(await SqlCatalogTestHelpers.ReadAsync(root.Database.Current, query)).IsEqualTo("7");
    }

    /// <summary>A manifest lists every created table once and with its own file.</summary>
    /// <param name="before">Manifest text.</param>
    /// <param name="after">Replacement.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("\"tables\": [", "\"tables\": [{\"name\": \"T\", \"file\": \"T.json\"},")]
    [Arguments("\"schema\": [", "\"schema\": [\"CREATE TABLE more (id INTEGER)\",")]
    [Arguments("t.json", "table-1.json")]
    public async Task TablesMatchTheirDefinitions(string before, string after)
    {
        using var root = new TransferRoot();
        await SqlCatalogTestHelpers.SetupAsync(root.Database, "CREATE TABLE t (id INTEGER); INSERT INTO t VALUES (7)");
        _ = await root.ExecuteAsync(Export);
        var text = await File.ReadAllTextAsync(root.Combine(Manifest));
        await File.WriteAllTextAsync(root.Combine(Manifest), text.Replace(before, after, StringComparison.Ordinal));
        var copy = root.Create();
        await Assert.That(async () => await copy.ExecuteSqlAsync(Import, CancellationToken.None)).Throws<InvalidDataException>();
        await Assert.That(copy.Current.Version).IsEqualTo(0L);
    }

    /// <summary>A host transaction that goes on after a failed import keeps nothing of it.</summary>
    /// <param name="file">Changed file.</param>
    /// <param name="before">Text in the file.</param>
    /// <param name="after">Replacement.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("out/x.json", "\"v\":1", "\"v\":\"wrong\"")]
    [Arguments("out/a.json", "\"b\":1", "\"b\":9")]
    [Arguments(Manifest, "\"current\": 1", "\"current\": 99")]
    public async Task FailedImportLeavesTheTransactionAsItWas(string file, string before, string after)
    {
        using var root = new TransferRoot();
        await SqlCatalogTestHelpers.SetupAsync(
            root.Database,
            "CREATE SCHEMA s; CREATE TYPE m AS ENUM ('a'); CREATE MACRO two() AS 2; CREATE SEQUENCE q MAXVALUE 5; CREATE TABLE x (v INTEGER DEFAULT nextval('q')); INSERT INTO x DEFAULT VALUES; "
            + "CREATE TABLE a (id INTEGER PRIMARY KEY, b INTEGER); CREATE TABLE b (id INTEGER PRIMARY KEY, a INTEGER REFERENCES a(id)); INSERT INTO a VALUES (1, NULL); INSERT INTO b VALUES (1, 1); "
            + "ALTER TABLE a ADD FOREIGN KEY (b) REFERENCES b(id); UPDATE a SET b = 1");
        _ = await root.ExecuteAsync(Export);
        var text = await File.ReadAllTextAsync(root.Combine(file));
        await Assert.That(text).Contains(before);
        await File.WriteAllTextAsync(root.Combine(file), text.Replace(before, after, StringComparison.Ordinal));
        var copy = root.Create();
        _ = await copy.ExecuteSqlAsync("CREATE TABLE own (id INTEGER)", CancellationToken.None);
        _ = await copy.WriteAsync(
            static async (staged, token) =>
            {
                _ = await staged.ExecuteSqlAsync("INSERT INTO own VALUES (1)", token);
                await Assert.That(async () => await staged.ExecuteSqlAsync(Import, token)).ThrowsException();
                _ = await staged.ExecuteSqlAsync("INSERT INTO own VALUES (2)", token);
            },
            CancellationToken.None);
        await Assert.That(await SqlCatalogTestHelpers.ReadAsync(copy.Current, Names)).IsEqualTo("main.own");
        await Assert.That(await SqlCatalogTestHelpers.ReadAsync(copy.Current, "SELECT count(*) FROM own")).IsEqualTo("2");
        await Assert.That(copy.Current.SequenceNames).IsEmpty();
        foreach (var statement in new[] { "CREATE SCHEMA s", "CREATE TYPE m AS ENUM ('b')", "CREATE MACRO two() AS 3" })
        {
            _ = await copy.ExecuteSqlAsync(statement, CancellationToken.None);
        }
    }

    /// <summary>A cancelled export publishes no folder, and a cancelled import changes nothing.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task CancellationLeavesNothing()
    {
        using var root = new TransferRoot();
        _ = await root.ExecuteAsync("CREATE TABLE t AS SELECT range AS i, repeat('x', 50) AS s FROM range(200000)");
        _ = await root.ExecuteAsync(Export);
        var copy = root.Create();
        using (var canceled = new CancellationTokenSource())
        {
            var importing = copy.ExecuteSqlAsync(Import, canceled.Token).AsTask();
            await canceled.CancelAsync();
            await Assert.That(async () => await importing).Throws<OperationCanceledException>();
        }

        await Assert.That(copy.Current.Version).IsEqualTo(0L);
        using var stopped = new CancellationTokenSource();
        var exporting = root.Database.ExecuteSqlAsync("EXPORT DATABASE 'late' (FORMAT json)", stopped.Token).AsTask();
        await stopped.CancelAsync();
        await Assert.That(async () => await exporting).Throws<OperationCanceledException>();
        await Assert.That(string.Join(',', Array.ConvertAll(Directory.GetFileSystemEntries(root.Path), Path.GetFileName))).IsEqualTo("out");
        _ = await copy.ExecuteSqlAsync(Import, CancellationToken.None);
    }

    /// <summary>A map with composite keys is read from entries with exactly a key and a value.</summary>
    /// <param name="value">JSON value.</param>
    /// <param name="type">Column type.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("[7]", "MAP(INTEGER[], INTEGER)")]
    [Arguments("[{\"key\":[1]}]", "MAP(INTEGER[], INTEGER)")]
    [Arguments("[{\"key\":[1],\"values\":1}]", "MAP(INTEGER[], INTEGER)")]
    [Arguments("[{\"keys\":[1],\"value\":1}]", "MAP(INTEGER[], INTEGER)")]
    [Arguments("[{\"key\":null,\"value\":1}]", "MAP(INTEGER[], INTEGER)")]
    [Arguments("[{\"key\":[1],\"value\":1},{\"key\":[1],\"value\":2}]", "MAP(INTEGER[], INTEGER)")]
    [Arguments("7", "MAP(INTEGER[], INTEGER)")]
    [Arguments("[{\"key\":\"a\",\"value\":1}]", "MAP(VARCHAR, INTEGER)")]
    public async Task DamagedMapEntriesAreRejected(string value, string type)
    {
        using var root = new TransferRoot();
        _ = await root.ExecuteAsync($"CREATE TABLE t (m {type})");
        await File.WriteAllTextAsync(root.Combine("m.json"), $"{{\"m\":{value}}}");
        await Assert.That(async () => await root.ExecuteAsync("COPY t FROM 'm.json'")).Throws<FormatException>();
        await Assert.That(await SqlCatalogTestHelpers.ReadAsync(root.Database.Current, "SELECT count(*) FROM t")).IsEqualTo("0");
    }
}
