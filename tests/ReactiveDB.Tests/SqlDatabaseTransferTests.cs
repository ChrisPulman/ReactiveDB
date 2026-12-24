// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies SQL EXPORT DATABASE and IMPORT DATABASE through a host-granted file root.</summary>
public sealed class SqlDatabaseTransferTests
{
    /// <summary>Rows in the exported catalog.</summary>
    private const long Exported = 4;

    /// <summary>A valid empty manifest.</summary>
    private const string Empty = """{"format":"ReactiveDB export","version":1,"data":"csv","schema":[],"tables":[],"sequences":[]}""";

    /// <summary>Import of the blank directory.</summary>
    private const string ImportBlank = "IMPORT DATABASE 'blank'";

    /// <summary>One byte more than the largest accepted manifest.</summary>
    private const int Oversized = (16 << 20) + 1;

    /// <summary>Host table name.</summary>
    private const string HostTable = "host_rows";

    /// <summary>Manifest file name.</summary>
    private const string Manifest = "manifest.json";

    /// <summary>Statements that build a catalog with dependencies, indexes, sequences and views.</summary>
    private static readonly string[] Catalog =
    [
        "CREATE SEQUENCE ids START WITH 10 INCREMENT BY 5",
        "CREATE SEQUENCE spare MAXVALUE 3 CYCLE",
        "CREATE TABLE parent (id INTEGER PRIMARY KEY, name VARCHAR NOT NULL UNIQUE)",
        "CREATE TABLE child (id BIGINT PRIMARY KEY DEFAULT nextval('ids'), parent_id INTEGER REFERENCES parent(id), note VARCHAR)",
        "CREATE UNIQUE INDEX child_note ON child (note, parent_id)",
        "CREATE INDEX child_parent ON child (parent_id)",
        "CREATE UNIQUE INDEX child_missing ON child (parent_id) WHERE note IS NULL",
        "CREATE INDEX child_present ON child (parent_id) WHERE note IS NOT NULL",
        "INSERT INTO parent VALUES (1, 'a'), (2, 'b')",
        "INSERT INTO child (parent_id, note) VALUES (1, 'x'), (2, NULL)",
        "CREATE VIEW kids AS SELECT c.id, p.name FROM child c JOIN parent p ON c.parent_id = p.id",
        "CREATE VIEW all_names (label) AS SELECT all_names.name FROM kids all_names",
    ];

    /// <summary>IO-11: export then import into a fresh database gives the same catalog, rows and sequence positions.</summary>
    /// <param name="format">Data file format.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("csv")]
    [Arguments("json")]
    [Arguments("parquet")]
    public async Task ExportImportRoundTrip(string format)
    {
        using var root = new TransferRoot();
        foreach (var statement in Catalog)
        {
            _ = await root.ExecuteAsync(statement);
        }

        var version = root.Database.Current.Version;
        await Assert.That(await root.ExecuteAsync($"EXPORT DATABASE 'out/first' (FORMAT {format})")).IsEqualTo(Exported);
        await Assert.That(root.Database.Current.Version).IsEqualTo(version);
        await Assert.That(Directory.GetFileSystemEntries(root.Combine("out"))).IsEquivalentTo([Path.Combine(root.Path, "out", "first")]);

        var copy = root.Create();
        await Assert.That(await copy.ExecuteSqlAsync("IMPORT DATABASE 'out/first'", CancellationToken.None)).IsEqualTo(Exported);
        await Assert.That(copy.Current.Version).IsEqualTo(1L);
        var schema = await File.ReadAllTextAsync(root.Combine("out/first/schema.sql"));
        await Assert.That(schema).Contains("CREATE UNIQUE INDEX child_missing ON child (parent_id) WHERE note IS NULL");
        await Assert.That(schema).Contains("CREATE INDEX child_present ON child (parent_id) WHERE note IS NOT NULL");
        _ = await copy.ExecuteSqlAsync($"EXPORT DATABASE 'second' (FORMAT {format})", CancellationToken.None);
        await Assert.That(await File.ReadAllTextAsync(root.Combine("second/schema.sql"))).IsEqualTo(await File.ReadAllTextAsync(root.Combine("out/first/schema.sql")));
        await Assert.That(await File.ReadAllTextAsync(root.Combine("second/load.sql"))).Contains($"COPY parent FROM 'parent.{format}' (FORMAT {format.ToUpperInvariant()});");
        string[] queries = ["SELECT * FROM parent ORDER BY id", "SELECT * FROM child ORDER BY id", "SELECT * FROM kids ORDER BY id", "SELECT * FROM all_names ORDER BY label"];
        foreach (var query in queries)
        {
            await Assert.That(await TransferRoot.RowsAsync(copy.Current, query)).IsEquivalentTo(await TransferRoot.RowsAsync(root.Database.Current, query));
        }

        var next = await root.Database.ExecuteReturningAsync("SELECT nextval('ids') AS n", CancellationToken.None);
        var imported = await copy.ExecuteReturningAsync("SELECT nextval('ids') AS n", CancellationToken.None);
        await Assert.That(imported[0]["n"]).IsEqualTo(next[0]["n"]);
        await Assert.That(async () => await copy.ExecuteSqlAsync("INSERT INTO child VALUES (99, 3, 'orphan')", CancellationToken.None)).Throws<InvalidOperationException>();
    }

    /// <summary>Existing destinations, host tables and unsupported Parquet types fail without leaving a directory.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ExportFailuresPublishNothing()
    {
        using var root = new TransferRoot();
        _ = await root.ExecuteAsync("CREATE TABLE money (amount DECIMAL(18,2))");
        _ = await root.ExecuteAsync("INSERT INTO money VALUES (1.25)");
        await Assert.That(async () => await root.ExecuteAsync("EXPORT DATABASE 'x' (FORMAT parquet)")).Throws<NotSupportedException>();
        await Assert.That(Directory.GetFileSystemEntries(root.Path)).IsEmpty();
        _ = Directory.CreateDirectory(root.Combine("exists"));
        await Assert.That(async () => await root.ExecuteAsync("EXPORT DATABASE 'exists'")).Throws<IOException>();

        var typed = root.Create();
        _ = await typed.WriteAsync(
            static (transaction, token) =>
            {
                _ = transaction.Create(new TableDefinition<int, int>(HostTable, static row => row));
                token.ThrowIfCancellationRequested();
                return ValueTask.CompletedTask;
            },
            CancellationToken.None);
        var error = await Assert.ThrowsAsync<NotSupportedException>(async () => await typed.ExecuteSqlAsync("EXPORT DATABASE 'y'", CancellationToken.None));
        await Assert.That(error!.Message).Contains(HostTable);
        await Assert.That(Directory.GetFileSystemEntries(root.Path)).IsEquivalentTo([root.Combine("exists")]);
    }

    /// <summary>A missing manifest or data file fails validation before any catalog change.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ImportValidatesFilesFirst()
    {
        using var root = new TransferRoot();
        foreach (var statement in Catalog)
        {
            _ = await root.ExecuteAsync(statement);
        }

        _ = await root.ExecuteAsync("EXPORT DATABASE 'full'");
        _ = Directory.CreateDirectory(root.Combine("blank"));
        var copy = root.Create();
        await Assert.That(async () => await copy.ExecuteSqlAsync(ImportBlank, CancellationToken.None)).Throws<FileNotFoundException>();
        File.Delete(root.Combine("full/child.csv"));
        await Assert.That(async () => await copy.ExecuteSqlAsync("IMPORT DATABASE 'full'", CancellationToken.None)).Throws<FileNotFoundException>();
        await Assert.That(copy.Current.Version).IsEqualTo(0L);
        await Assert.That(async () => await root.ExecuteAsync(ImportBlank)).Throws<FileNotFoundException>();

        await File.WriteAllTextAsync(root.Combine($"blank/{Manifest}"), Empty);
        await Assert.That(await copy.ExecuteSqlAsync(ImportBlank, CancellationToken.None)).IsEqualTo(0L);
    }

    /// <summary>Importing over existing objects fails and rolls back the whole import.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ImportConflictsRollBack()
    {
        using var root = new TransferRoot();
        foreach (var statement in Catalog)
        {
            _ = await root.ExecuteAsync(statement);
        }

        _ = await root.ExecuteAsync("EXPORT DATABASE 'full'");
        var copy = root.Create();
        _ = await copy.ExecuteSqlAsync("CREATE TABLE kids (id INTEGER)", CancellationToken.None);
        await Assert.That(async () => await copy.ExecuteSqlAsync("IMPORT DATABASE 'full'", CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(copy.Current.Names).IsEquivalentTo(["kids"]);
        await Assert.That(copy.Current.SequenceNames).IsEmpty();
    }

    /// <summary>Malformed, foreign, oversized or unsafe manifests are rejected as invalid data.</summary>
    /// <param name="manifest">Manifest text, or an empty string for an oversized manifest.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("not json")]
    [Arguments("{}")]
    [Arguments("""{"format":1}""")]
    [Arguments("""{"format":"ReactiveDB export","version":1.5}""")]
    [Arguments("""{"format":"ReactiveDB export","version":2}""")]
    [Arguments("""{"format":"Other","version":1}""")]
    [Arguments("""{"format":"ReactiveDB export","version":1,"data":"xml"}""")]
    [Arguments("""{"format":"ReactiveDB export","version":1,"data":"csv","schema":["COPY t FROM 'x.csv'"]}""")]
    [Arguments("""{"format":"ReactiveDB export","version":1,"data":"csv","schema":[null]}""")]
    [Arguments("""{"format":"ReactiveDB export","version":1,"data":"csv","schema":[],"tables":[{"name":"a-b","file":"a-b.csv"}]}""")]
    [Arguments("""{"format":"ReactiveDB export","version":1,"data":"csv","schema":[],"tables":[{"name":"t","file":"../t.csv"}]}""")]
    [Arguments("""{"format":"ReactiveDB export","version":1,"data":"csv","schema":[],"tables":[],"sequences":[{"name":"s","current":"x"}]}""")]
    [Arguments("")]
    public async Task RejectsInvalidManifests(string manifest)
    {
        using var root = new TransferRoot();
        _ = Directory.CreateDirectory(root.Combine("bad"));
        var path = root.Combine($"bad/{Manifest}");
        if (manifest.Length == 0)
        {
            await using var stream = File.Create(path);
            stream.SetLength(Oversized);
        }
        else
        {
            await File.WriteAllTextAsync(path, manifest);
        }

        await Assert.That(async () => await root.ExecuteAsync("IMPORT DATABASE 'bad'")).Throws<InvalidDataException>();
        await Assert.That(root.Database.Current.Version).IsEqualTo(0L);
    }
}
