// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static ReactiveDB.Tests.SqlCatalogTestHelpers;

namespace ReactiveDB.Tests;

/// <summary>IO-11 keeps quoted names in files, copies and exports.</summary>
public sealed class SqlQuotedStorageTests
{
    /// <summary>Paged checkpoint format.</summary>
    private const int Paged = 2;

    /// <summary>Checkpoint format with separate sections.</summary>
    private const int Sections = 3;

    /// <summary>Objects whose names need quotes.</summary>
    private const string Setup = """"
        CREATE SCHEMA "my s";
        CREATE TABLE "a.b" ("item id" INTEGER PRIMARY KEY, "select" VARCHAR, "say ""x""" INTEGER);
        INSERT INTO "a.b" VALUES (1, 'x', 5), (2, 'y', 6);
        CREATE TABLE "my s"."Case T" ("ref id" INTEGER REFERENCES "a.b" ("item id"), "n n" INTEGER DEFAULT 3);
        INSERT INTO "my s"."Case T" ("ref id") VALUES (1);
        CREATE UNIQUE INDEX "ix 1" ON "a.b" ("select");
        CREATE VIEW "v w" AS SELECT "item id" AS "i d", "select" FROM "a.b";
        """";

    /// <summary>Reads each object by its written name.</summary>
    private const string Content = """"
        SELECT string_agg("item id" || "select" || "say ""x""", ',' ORDER BY "item id") FROM "a.b"
        """";

    /// <summary>Quoted CSV output of the table.</summary>
    private const string Csv = "item id,select,\"say \"\"x\"\"\"\n1,x,5\n2,y,6\n";

    /// <summary>The journal and every checkpoint format restore the same names, keys and indexes.</summary>
    /// <param name="format">Checkpoint format, or zero for journal replay.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(Paged)]
    [Arguments(Sections)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task Reopens(int format) => WithPathAsync(async path =>
    {
        var token = CancellationToken.None;
        await using (var file = await DatabaseFile.OpenAsync(path, new(), token))
        {
            _ = await file.ExecuteBatchAsync(Setup, token);
            await (format switch
            {
                1 => file.CheckpointAsync(token),
                Paged => file.CheckpointPagedAsync(token),
                Sections => file.CheckpointFormat3Async(token),
                _ => ValueTask.CompletedTask,
            });
        }

        await using var reopened = await DatabaseFile.OpenAsync(path, new(), token);
        await CheckAsync(reopened.Current);
        await Assert.That(async () => await reopened.ExecuteSqlAsync("INSERT INTO \"a.b\" VALUES (3, 'x', 0)", token)).Throws<InvalidOperationException>();
        await Assert.That(async () => await reopened.ExecuteSqlAsync("INSERT INTO \"my s\".\"Case T\" VALUES (9, 9)", token)).Throws<InvalidOperationException>();
        _ = await reopened.ExecuteSqlAsync("DROP INDEX \"ix 1\"", token);
        await Assert.That(await reopened.ExecuteSqlAsync("INSERT INTO \"a.b\" VALUES (3, 'x', 0)", token)).IsEqualTo(1L);
    });

    /// <summary>Only a file with a quoted name has the payload version that needs a newer reader.</summary>
    /// <param name="sql">Definition.</param>
    /// <param name="quoted">Whether the definition needs the new version.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("CREATE TABLE \"plain\" (\"id\" INTEGER)", false)]
    [Arguments("CREATE TABLE \"a b\" (id INTEGER)", true)]
    [Arguments("CREATE TABLE plain (\"i d\" INTEGER)", true)]
    [Arguments("CREATE SCHEMA \"s s\"", true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task PayloadVersionIsWrittenOnUse(string sql, bool quoted) => WithPathAsync(async path =>
    {
        var token = CancellationToken.None;
        await using var file = await DatabaseFile.OpenAsync(path, new(), token);
        _ = await file.ExecuteSqlAsync("CREATE TABLE first (i INTEGER)", token);
        _ = await file.ExecuteSqlAsync(sql, token);
        var journal = Directory.GetFiles($"{path}.wal", "*.wal");
        Array.Sort(journal, StringComparer.Ordinal);
        await Assert.That((await File.ReadAllTextAsync(journal[^1])).Contains(RecoveryFraming.NameJournal, StringComparison.Ordinal)).IsEqualTo(quoted);
        await file.CheckpointAsync(token);
        await Assert.That((await File.ReadAllTextAsync(path)).Contains(RecoveryFraming.NameCheckpoint, StringComparison.Ordinal)).IsEqualTo(quoted);
    });

    /// <summary>COPY writes and reads the written names in every row format.</summary>
    /// <param name="format">File format.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("csv")]
    [Arguments("json")]
    [Arguments("parquet")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task Copies(string format) => WithPathAsync(async path =>
    {
        var token = CancellationToken.None;
        var root = Path.GetDirectoryName(path)!;
        var database = new Database { FileTransferRoot = root };
        await SetupAsync(database, Setup);
        var target = Path.Combine(root, $"out.{format}");
        _ = await database.ExecuteSqlAsync($"COPY \"a.b\" (\"item id\", \"select\", \"say \"\"x\"\"\") TO '{target}' (FORMAT {format})", token);
        if (format == "csv")
        {
            await Assert.That((await File.ReadAllTextAsync(target)).Replace("\r", string.Empty, StringComparison.Ordinal)).IsEqualTo(Csv);
        }

        _ = await database.ExecuteSqlAsync("CREATE TABLE \"b.c\" (\"item id\" INTEGER, \"select\" VARCHAR, \"say \"\"x\"\"\" INTEGER)", token);
        const long rows = 2;
        await Assert.That(await database.ExecuteSqlAsync($"COPY \"b.c\" FROM '{target}' (FORMAT {format})", token)).IsEqualTo(rows);
        await Assert.That(await ReadAsync(database.Current, Content.Replace("a.b", "b.c", StringComparison.Ordinal))).IsEqualTo("1x5,2y6");
        var before = database.Current.Version;
        await Assert.That(async () => await database.ExecuteSqlAsync($"COPY \"no.pe\" FROM '{target}' (FORMAT {format})", token)).Throws<KeyNotFoundException>();
        await Assert.That(async () => await database.ExecuteSqlAsync($"COPY \"a.b\" (\"no pe\") TO '{target}.2' (FORMAT {format})", token)).Throws<Exception>();
        await Assert.That(database.Current.Version).IsEqualTo(before);
        await Assert.That(File.Exists($"{target}.2")).IsFalse();
    });

    /// <summary>COPY splits files by a quoted column, and rejects a malformed name before it writes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task PartitionsByQuotedColumn() => WithPathAsync(static async path =>
    {
        var token = CancellationToken.None;
        var root = Path.GetDirectoryName(path)!;
        var database = new Database { FileTransferRoot = root };
        await SetupAsync(database, Setup);
        var target = Path.Combine(root, "parts");
        await Assert.That(async () => await database.ExecuteSqlAsync($"COPY \"a.b\" TO '{target}' (FORMAT csv, PARTITION_BY (\"select))", token)).Throws<FormatException>();
        await Assert.That(Directory.Exists(target)).IsFalse();
        _ = await database.ExecuteSqlAsync($"COPY \"a.b\" TO '{target}' (FORMAT csv, PARTITION_BY (\"select\"))", token);
        await Assert.That(Directory.Exists(Path.Combine(target, "select=x"))).IsTrue();
        await Assert.That(Directory.Exists(Path.Combine(target, "select=y"))).IsTrue();
    });

    /// <summary>An export restores every quoted object in a new database.</summary>
    /// <param name="format">Data format.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("csv")]
    [Arguments("parquet")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task Exports(string format) => WithPathAsync(async path =>
    {
        var token = CancellationToken.None;
        var root = Path.GetDirectoryName(path)!;
        var target = Path.Combine(root, "export");
        var source = new Database { FileTransferRoot = root };
        await SetupAsync(source, Setup);
        _ = await source.ExecuteSqlAsync($"EXPORT DATABASE '{target}' (FORMAT {format})", token);
        var schema = await File.ReadAllTextAsync(Path.Combine(target, "schema.sql"));
        await Assert.That(schema).Contains("CREATE SCHEMA IF NOT EXISTS \"my s\"").And.Contains("CREATE TABLE \"my s\".\"Case T\"").And.Contains("\"say \"\"x\"\"\"");
        await Assert.That(schema.Contains(SqlQuotedNames.Marker)).IsFalse();
        await using (var file = await DatabaseFile.OpenAsync(path, new(), token))
        {
            file.FileTransferRoot = root;
            _ = await file.ExecuteSqlAsync($"IMPORT DATABASE '{target}'", token);
            await CheckAsync(file.Current);
        }

        await using var reopened = await DatabaseFile.OpenAsync(path, new(), token);
        await CheckAsync(reopened.Current);
        reopened.FileTransferRoot = root;
        var before = reopened.Current.Version;
        await Assert.That(async () => await reopened.ExecuteSqlAsync($"IMPORT DATABASE '{target}'", token)).Throws<InvalidOperationException>();
        await Assert.That(reopened.Current.Version).IsEqualTo(before);
    });

    /// <summary>The manifest has a new version only when it needs one. A later version is rejected.</summary>
    /// <param name="setup">Exported objects.</param>
    /// <param name="version">Manifest version.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("CREATE TABLE t (i INTEGER)", 1)]
    [Arguments("CREATE TABLE \"t t\" (i INTEGER)", 3)]
    [Arguments("CREATE SCHEMA s; CREATE TABLE s.t (i INTEGER)", 3)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ManifestVersions(string setup, int version) => WithPathAsync(async path =>
    {
        var token = CancellationToken.None;
        var root = Path.GetDirectoryName(path)!;
        var target = Path.Combine(root, "export");
        var database = new Database { FileTransferRoot = root };
        await SetupAsync(database, setup);
        _ = await database.ExecuteSqlAsync($"EXPORT DATABASE '{target}'", token);
        var manifest = Directory.GetFiles(target, "*.json")[0];
        var text = await File.ReadAllTextAsync(manifest);
        using var document = System.Text.Json.JsonDocument.Parse(text);
        await Assert.That(document.RootElement.GetProperty(nameof(version)).GetInt32()).IsEqualTo(version);
        var restored = new Database { FileTransferRoot = root };
        _ = await restored.ExecuteSqlAsync($"IMPORT DATABASE '{target}'", token);
        await Assert.That(await ReadAsync(restored.Current, "SHOW ALL TABLES")).IsEqualTo(await ReadAsync(database.Current, "SHOW ALL TABLES"));
        await File.WriteAllTextAsync(manifest, text.Replace($"\"version\": {version}", "\"version\": 4", StringComparison.Ordinal));
        await Assert.That(async () => await new Database { FileTransferRoot = root }.ExecuteSqlAsync($"IMPORT DATABASE '{target}'", token)).Throws<InvalidDataException>();
    });

    /// <summary>File columns are read by their written labels.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task FileLabels() => WithPathAsync(static async path =>
    {
        var token = CancellationToken.None;
        var root = Path.GetDirectoryName(path)!;
        var source = Path.Combine(root, "in.csv");
        await File.WriteAllTextAsync(source, Csv, token);
        var database = new Database { FileTransferRoot = root };
        var rows = await database.QueryFilesSqlAsync($"SELECT \"f f\".\"item id\", \"select\" FROM read_csv('{source}') AS \"f f\" ORDER BY \"item id\" DESC", token).ToArrayAsync(token);
        await Assert.That(string.Join(',', rows[0].Keys)).IsEqualTo("item id,select");
        await Assert.That(rows[0]["select"]).IsEqualTo("y");
        await Assert.That(async () => await database.QueryFilesSqlAsync($"SELECT \"no pe\" FROM read_csv('{source}')", token).ToArrayAsync(token)).Throws<ArgumentException>();
    });

    /// <summary>Checks tables, keys, the view and the index.</summary>
    /// <param name="snapshot">Database state.</param>
    /// <returns>Completion.</returns>
    private static async Task CheckAsync(DatabaseSnapshot snapshot)
    {
        await Assert.That(await ReadAsync(snapshot, Content)).IsEqualTo("1x5,2y6");
        await Assert.That(await ReadAsync(snapshot, "SELECT \"n n\" FROM \"my s\".\"Case T\" WHERE \"ref id\" = 1")).IsEqualTo("3");
        await Assert.That(await ReadAsync(snapshot, "SELECT \"i d\" FROM \"v w\" ORDER BY \"i d\" DESC")).IsEqualTo("2,1");
        await Assert.That(await ReadAsync(snapshot, "SELECT index_name FROM reactivedb_indexes() WHERE index_name = 'ix 1'")).IsEqualTo("ix 1");
        await Assert.That(await ReadAsync(snapshot, "SELECT table_name FROM information_schema.tables WHERE table_schema = 'my s'")).IsEqualTo("Case T");
    }
}
