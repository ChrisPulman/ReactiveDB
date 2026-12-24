// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static ReactiveDB.Tests.SqlCatalogTestHelpers;

namespace ReactiveDB.Tests;

/// <summary>Checks exact integer membership through native DDL and SQLite migration.</summary>
public sealed class SqlIntegerIndexGuardTests
{
    /// <summary>Source table carrying an integer flag.</summary>
    private const string Partials = "partials";

    /// <summary>Preview, strict migration, replay and checkpoints preserve the same ownership policy.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MigrateAsync()
    {
        var token = CancellationToken.None;
        await using var stream = new MemoryStream(SqliteSkippedIndexTests.Fixture());
        await using var source = await SqliteSnapshot.OpenAsync(stream, true, token);
        string[] tables = [Partials];
        var preview = await SqliteMigration.InspectIndexesAsync(source, tables, token);
        await Assert.That(preview is [{ CanRebuild: true }]).IsTrue();
        await WithPathAsync(async path =>
        {
            await using (var db = await DatabaseFile.OpenAsync(path, new(), token))
            {
                _ = await SqliteMigration.ImportTablesAsync(db, source, tables, 1, SqliteIndexImportMode.RequireAll, token);
                _ = await db.ExecuteSqlAsync("INSERT INTO partials VALUES ('fresh', 0), ('fresh', 1), ('fresh', NULL)", token);
            }

            const string activate = "UPDATE partials SET flag = 1 WHERE value = 'fresh' AND flag = 0";
            await using (var db = await DatabaseFile.OpenAsync(path, new(), token))
            {
                var before = db.Current;
                await Assert.That(async () => await db.ExecuteSqlAsync(activate, token)).Throws<InvalidOperationException>();
                await Assert.That(db.Current).IsSameReferenceAs(before);
                await db.CheckpointAsync(token);
            }

            await using var reopened = await DatabaseFile.OpenAsync(path, new(), token);
            await Assert.That(await ReadAsync(reopened.Current, "SELECT sql FROM reactivedb_indexes() WHERE index_name = 'idx_partial'")).Contains("WHERE flag = 1");
            await Assert.That(async () => await reopened.ExecuteSqlAsync(activate, token)).Throws<InvalidOperationException>();
        });
    }

    /// <summary>Only equal signed predicates permit filtered lookup probes.</summary>
    /// <param name="type">Native integral storage.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("INTEGER")]
    [Arguments("BIGINT")]
    public async Task LookupAsync(string type)
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync($"CREATE TABLE readings(id INTEGER PRIMARY KEY, device INTEGER, state {type})", token);
        _ = await db.ExecuteSqlAsync("INSERT INTO readings VALUES (1,7,-2),(2,7,2),(3,7,NULL),(4,7,-2)", token);
        _ = await db.ExecuteSqlAsync("CREATE INDEX selected ON readings(device) WHERE state=-2", token);
        const string query = "SELECT id FROM readings WHERE device = 7 AND state = -2 ORDER BY id";
        await Assert.That(await SqlVectorizedFixture.PlanAsync(db, $"EXPLAIN {query}", "scan")).IsEqualTo("lookup index");
        await Assert.That(await ReadAsync(db.Current, query)).IsEqualTo("1,4");
        await Assert.That(await ReadAsync(db.Current, "SELECT id FROM readings WHERE device = 7 AND state = 2")).IsEqualTo("2");
        await Assert.That(await ReadAsync(db.Current, "SELECT id FROM readings WHERE device = 7 AND state IS NOT NULL ORDER BY id")).IsEqualTo("1,2,4");
        _ = await db.ExecuteSqlAsync("UPDATE readings SET state = -2 WHERE id = 3", token);
        await Assert.That(await ReadAsync(db.Current, query)).IsEqualTo("1,3,4");
    }

    /// <summary>Invalid numeric comparisons cannot become unconditional indexes.</summary>
    /// <param name="predicate">Unsupported operand or literal.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("id = 2147483648")]
    [Arguments("id = -2147483649")]
    [Arguments("id = 9223372036854775808")]
    [Arguments("label = 7")]
    public async Task RejectAsync(string predicate)
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE readings(id INTEGER, label VARCHAR)", default);
        await Assert.That(async () => await db.ExecuteSqlAsync($"CREATE INDEX rejected ON readings(label) WHERE {predicate}", default)).Throws<FormatException>();
    }

    /// <summary>SQLite expression translation is restricted to signed integer constants.</summary>
    /// <param name="predicate">Source membership condition.</param>
    /// <param name="supported">Whether translation is lossless.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("flag = -9223372036854775808", true)]
    [Arguments("flag = + 7", true)]
    [Arguments("flag = 9223372036854775808", false)]
    [Arguments("flag =", false)]
    [Arguments("other = 3", false)]
    [Arguments("x = 3", false)]
    [Arguments("flag = 1.0", false)]
    public async Task TranslateAsync(string predicate, bool supported)
    {
        var table = SqliteTableInfo.Parse("CREATE TABLE t(x TEXT, flag INTEGER)");
        var entry = new SqliteSchemaEntry("index", "ix", "t", 1, $"CREATE INDEX ix ON t(x) WHERE {predicate}");
        await Assert.That(SqliteImportIndex.TryRead(entry, out _, out _, tableInfo: table)).IsEqualTo(supported);
    }

    /// <summary>Integer affinity can still yield text storage after profiling.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CheckObservedStorageAsync()
    {
        await using var stream = new MemoryStream(SqliteSkippedIndexTests.Fixture());
        await using var source = await SqliteSnapshot.OpenAsync(stream, true, default);
        var (_, _, indexes) = await SqliteImportIndexes.PlanAsync(source, [Partials], SqliteIndexImportMode.Supported, default);
        var table = new SqlTable("value VARCHAR, flag VARCHAR");
        var targets = new Dictionary<string, SqlTable>(StringComparer.OrdinalIgnoreCase) { [Partials] = table };
        SqliteImportIndexes.Apply(indexes, targets, default);
        await Assert.That(table.HasIndexes).IsFalse();
        await Assert.That(() => SqliteImportIndexes.Apply(indexes, targets, default, SqliteIndexImportMode.RequireAll)).Throws<NotSupportedException>();
    }
}
