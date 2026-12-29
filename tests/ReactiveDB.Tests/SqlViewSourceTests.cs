// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;

namespace ReactiveDB.Tests;

/// <summary>Checks that definitions follow their sources and that dependency checks accept every stored name.</summary>
public sealed class SqlViewSourceTests
{
    /// <summary>Table with a view that reads every column.</summary>
    private const string Source = "CREATE TABLE t (a INTEGER, b INTEGER); INSERT INTO t VALUES (1, 2); CREATE VIEW v AS SELECT * FROM t; CREATE VIEW named (x, y) AS SELECT * FROM t";

    /// <summary>Reads a column that the view labels.</summary>
    private const string ReadNamed = "SELECT x FROM named";

    /// <summary>Reads a column of a dynamic view.</summary>
    private const string ReadDynamic = "SELECT b FROM named";

    /// <summary>Column checks use staged relations even without an extension registry.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task StagedColumnDependency()
    {
        var transaction = new DatabaseTransaction(new DatabaseSnapshot(0, ImmutableDictionary<string, ITableState>.Empty), false);
        _ = await transaction.ExecuteSqlAsync("CREATE TABLE staged (a INTEGER, b INTEGER)", CancellationToken.None);
        _ = await transaction.ExecuteSqlAsync("CREATE VIEW dependent AS SELECT a FROM staged", CancellationToken.None);
        await Assert.That(async () => await transaction.ExecuteSqlAsync("ALTER TABLE staged DROP COLUMN a", CancellationToken.None)).Throws<InvalidOperationException>();
        _ = await transaction.ExecuteSqlAsync("ALTER TABLE staged DROP COLUMN b", CancellationToken.None);
    }

    /// <summary>A dynamic view rebinds against the proposed table without removing unrelated macros.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DynamicColumnDependency()
    {
        var database = new Database();
        await SqlCatalogTestHelpers.SetupAsync(database, "CREATE TABLE t (k VARCHAR, n INTEGER); INSERT INTO t VALUES ('a', 1); "
            + "CREATE MACRO keys_only() AS TABLE SELECT k FROM t; CREATE VIEW totals AS PIVOT t ON k USING SUM(n)");
        await Assert.That(async () => await database.ExecuteSqlAsync("ALTER TABLE t DROP COLUMN n", default)).Throws<InvalidOperationException>();
        await Assert.That(await SqlCatalogTestHelpers.ReadAsync(database.Current, "SELECT * FROM totals")).IsEqualTo("1");
    }

    /// <summary>A dynamic view can lose an implicit grouping column even when all named inputs survive.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DynamicGroupingColumnDependency()
    {
        var database = new Database();
        await SqlCatalogTestHelpers.SetupAsync(database, "CREATE TABLE t (k VARCHAR, n INTEGER, g INTEGER); INSERT INTO t VALUES ('a', 1, 2); "
            + "CREATE VIEW totals AS PIVOT t ON k USING SUM(n)");
        await Assert.That(async () => await database.ExecuteSqlAsync("ALTER TABLE t DROP COLUMN g", default)).Throws<InvalidOperationException>();
        await Assert.That(await SqlCatalogTestHelpers.ReadAsync(database.Current, "SELECT g FROM totals")).IsEqualTo("2");
    }

    /// <summary>A wildcard view reports changed columns instead of returning the values of another column.</summary>
    /// <param name="change">Schema change that keeps the number of columns.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("ALTER TABLE t RENAME COLUMN a TO c; ALTER TABLE t RENAME COLUMN b TO a; ALTER TABLE t RENAME COLUMN c TO b")]
    [Arguments("CREATE OR REPLACE TABLE t (b INTEGER, a INTEGER); INSERT INTO t VALUES (2, 1)")]
    public async Task ChangedColumnsAreReported(string change)
    {
        foreach (var query in new[] { "SELECT a FROM v", "SELECT * FROM v", ReadNamed, "SELECT * FROM named" })
        {
            await SqlCatalogTestHelpers.RejectsAsync($"{Source}; {change}", query, typeof(FormatException));
        }

        var expected = change.StartsWith("ALTER TABLE t RENAME", StringComparison.Ordinal) ? "1" : "2";
        await SqlCatalogTestHelpers.ReadsAsync($"{Source}; {change}; CREATE OR REPLACE VIEW v AS SELECT b FROM t", "SELECT b FROM v", expected);
    }

    /// <summary>Column restrictions reject direct, wildcard and predicate dependencies atomically.</summary>
    /// <param name="behavior">Explicit or implicit restriction.</param>
    /// <param name="query">Dependent definition.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("", "SELECT a FROM t")]
    [Arguments(" RESTRICT", "SELECT * FROM t")]
    [Arguments(" RESTRICT", "SELECT b FROM t WHERE a = 1")]
    public async Task RestrictedColumnPreservesViews(string behavior, string query)
    {
        var database = new Database();
        await SqlCatalogTestHelpers.SetupAsync(database, $"CREATE TABLE t (a INTEGER, b INTEGER); INSERT INTO t VALUES (1, 2); CREATE VIEW dependent AS {query}");
        var before = database.Current;
        await Assert.That(async () => await database.ExecuteSqlAsync($"ALTER TABLE t DROP COLUMN a{behavior}", CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(database.Current).IsSameReferenceAs(before);
        await Assert.That(await SqlCatalogTestHelpers.ReadAsync(database.Current, "SELECT a FROM t")).IsEqualTo("1");
        await Assert.That(await SqlCatalogTestHelpers.ReadAsync(database.Current, "SELECT count(*) FROM dependent")).IsEqualTo("1");
    }

    /// <summary>Cascading removal follows chains while preserving views of surviving columns and other tables.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task CascadingColumnPreservesUnrelatedViews()
    {
        var database = new Database();
        await SqlCatalogTestHelpers.SetupAsync(database, "CREATE TABLE t (a INTEGER, b INTEGER); INSERT INTO t VALUES (1, 2); CREATE TABLE other (a INTEGER); INSERT INTO other VALUES (3); "
            + "CREATE VIEW direct AS SELECT a FROM t; CREATE VIEW indirect AS SELECT a FROM direct; CREATE VIEW wildcard AS SELECT * FROM t; "
            + "CREATE VIEW predicate AS SELECT b FROM t WHERE a = 1; CREATE VIEW surviving AS SELECT b FROM t; CREATE VIEW unrelated AS SELECT a FROM other");
        _ = await database.ExecuteSqlAsync("ALTER TABLE t DROP COLUMN a CASCADE", CancellationToken.None);
        var names = new HashSet<string>(database.Current.Names, StringComparer.OrdinalIgnoreCase);
        foreach (var name in new[] { "direct", "indirect", "wildcard", "predicate" })
        {
            await Assert.That(names.Contains(name)).IsFalse();
        }

        await Assert.That(await SqlCatalogTestHelpers.ReadAsync(database.Current, "SELECT b FROM surviving")).IsEqualTo("2");
        await Assert.That(await SqlCatalogTestHelpers.ReadAsync(database.Current, "SELECT a FROM unrelated")).IsEqualTo("3");
    }

    /// <summary>A view of another column permits an explicit restricted removal.</summary>
    /// <returns>Completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RestrictedColumnPreservesUnrelatedColumnView() => SqlCatalogTestHelpers.ReadsAsync(
        "CREATE TABLE t (a INTEGER, b INTEGER); INSERT INTO t VALUES (1, 2); CREATE VIEW surviving AS SELECT b FROM t; ALTER TABLE t DROP COLUMN a RESTRICT",
        "SELECT b FROM surviving",
        "2");

    /// <summary>A stored view keeps the check after a restart.</summary>
    /// <returns>Completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ChangedColumnsAreReportedAfterRestart() => SqlCatalogTestHelpers.WithPathAsync(static async path =>
    {
        var token = CancellationToken.None;
        await using (var file = await DatabaseFile.OpenAsync(path, new(), token))
        {
            foreach (var statement in Source.Split(';'))
            {
                _ = await file.ExecuteSqlAsync(statement, token);
            }
        }

        await using var reopened = await DatabaseFile.OpenAsync(path, new(), token);
        await Assert.That(await SqlCatalogTestHelpers.ReadAsync(reopened.Current, ReadNamed)).IsEqualTo("1");
        _ = await reopened.ExecuteSqlAsync("ALTER TABLE t RENAME COLUMN a TO c", token);
        await Assert.That(async () => await SqlCatalogTestHelpers.ReadAsync(reopened.Current, ReadNamed)).Throws<FormatException>();
    });

    /// <summary>A definition of an earlier release has no source names and keeps its labels by position.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task EarlierDefinitionKeepsPositions()
    {
        using var document = System.Text.Json.JsonDocument.Parse("""["SELECT * FROM t","x","y"]""");
        var view = SqlView.Read(document.RootElement);
        var database = new Database();
        await SqlCatalogTestHelpers.SetupAsync(database, "CREATE TABLE t (a INTEGER, b INTEGER); INSERT INTO t VALUES (1, 2)");
        await Assert.That(await SqlCatalogTestHelpers.ReadAsync(WithView(database.Current, view), "SELECT y FROM named")).IsEqualTo("2");
    }

    /// <summary>A dynamic definition of an earlier release compares its labels with the current columns.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task EarlierDynamicDefinitionComparesLabels()
    {
        using var document = System.Text.Json.JsonDocument.Parse("""["PIVOT t ON k USING sum(n)","a","b"]""");
        var view = SqlView.Read(document.RootElement);
        var token = CancellationToken.None;
        var database = new Database();
        await SqlCatalogTestHelpers.SetupAsync(database, "CREATE TABLE t (k VARCHAR, n INTEGER); INSERT INTO t VALUES ('a', 1), ('b', 2)");
        await Assert.That(await SqlCatalogTestHelpers.ReadAsync(WithView(database.Current, view), ReadDynamic)).IsEqualTo("2");
        _ = await database.ExecuteSqlAsync("INSERT INTO t VALUES ('c', 3)", token);
        await Assert.That(async () => await SqlCatalogTestHelpers.ReadAsync(WithView(database.Current, view), ReadDynamic)).Throws<FormatException>();
    }

    /// <summary>A foreign key to another schema does not block unrelated drops.</summary>
    /// <param name="drop">Drop statement.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("DROP TABLE other")]
    [Arguments("DROP VIEW seen")]
    [Arguments("DROP TYPE mood")]
    [Arguments("DROP MACRO twice")]
    [Arguments("DROP SEQUENCE ids")]
    public async Task SchemaReferenceAllowsDrops(string drop)
    {
        const string setup = "CREATE SCHEMA s; CREATE TABLE s.parent (id INTEGER PRIMARY KEY); CREATE TABLE child (id INTEGER REFERENCES s.parent(id)); "
            + "CREATE TABLE other (id INTEGER); CREATE VIEW seen AS SELECT id FROM child; CREATE TYPE mood AS ENUM ('ok'); CREATE MACRO twice(x) AS x * 2; CREATE SEQUENCE ids";
        await SqlCatalogTestHelpers.ReadsAsync($"{setup}; {drop}", "SELECT count(*) FROM child", "0");
        await SqlCatalogTestHelpers.RejectsAsync($"{setup}; {drop}", "DROP TABLE s.parent", typeof(InvalidOperationException));
    }

    /// <summary>Only tables and views have a RENAME TO form.</summary>
    /// <param name="statement">Rename statement.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("ALTER SCHEMA s RENAME TO other")]
    [Arguments("ALTER DATABASE s RENAME TO other")]
    [Arguments("ALTER TYPE s RENAME TO other")]
    public async Task UnsupportedRenameIsAFormatError(string statement)
    {
        var database = new Database();
        await SqlCatalogTestHelpers.SetupAsync(database, "CREATE SCHEMA s");
        var error = await Assert.That(async () => await database.ExecuteSqlAsync(statement, CancellationToken.None)).Throws<FormatException>();
        await Assert.That(error!.Message).StartsWith("RENAME TO supports");
    }

    /// <summary>Adds a stored definition to a snapshot.</summary>
    /// <param name="current">Snapshot.</param>
    /// <param name="view">Definition.</param>
    /// <returns>Snapshot with the view.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static DatabaseSnapshot WithView(DatabaseSnapshot current, SqlView view) =>
        new(current.Version, current.Tables.Add("named", view), current.CommitId, current.RandomState);
}
