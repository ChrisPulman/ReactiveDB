// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static ReactiveDB.Tests.SqlCatalogTestHelpers;

namespace ReactiveDB.Tests;

/// <summary>Preserves expression index definitions across durable and logical schema changes.</summary>
public sealed class SqlExpressionIndexStorageTests
{
    /// <summary>Catalog projection of the standalone composite index.</summary>
    private const string UniqueExpressions = "SELECT expressions FROM reactivedb_indexes() WHERE index_name = 'unique_case'";

    /// <summary>Replays expression projections and partial composite keys, then checkpoints their mutations.</summary>
    /// <param name="function">Case operation to persist.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("LOWER")]
    [Arguments("UPPER")]
    [Arguments("SQLITE_LOWER")]
    [Arguments("SQLITE_UPPER")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RecoverAsync(string function) =>
        WithPathAsync(async path =>
        {
            await using (var db = await DatabaseFile.OpenAsync(path, new(), default))
            {
                await InitializeAsync(db, function);
            }

            await using (var db = await DatabaseFile.OpenAsync(path, new(), default))
            {
                await VerifyAsync(db.Current, db, function);
                _ = await db.ExecuteSqlAsync("UPDATE entries SET label = 'Beta' WHERE id = 1", default);
                _ = await db.ExecuteSqlAsync("DELETE FROM entries WHERE id = 2", default);
                _ = await db.ExecuteSqlAsync("INSERT INTO entries VALUES (4,'Alpha',7,NULL)", default);
            }

            await using (var db = await DatabaseFile.OpenAsync(path, new(), default))
            {
                await Assert.That(await ReadAsync(db.Current, $"SELECT id FROM entries WHERE {function}(label) = {function}('alpha') AND code = 7 AND retired IS NULL")).IsEqualTo("4");
                await Assert.That(async () => await db.ExecuteSqlAsync("INSERT INTO entries VALUES (5,'ALPHA',7,NULL)", default)).Throws<InvalidOperationException>();
                await db.CheckpointAsync(default);
            }

            await using (var db = await DatabaseFile.OpenAsync(path, new(), default))
            {
                await Assert.That(await ReadAsync(db.Current, UniqueExpressions)).IsEqualTo($"{function}(label), code");
                await Assert.That(async () => await db.ExecuteSqlAsync("INSERT INTO entries VALUES (5,'BETA',7,NULL)", default)).Throws<InvalidOperationException>();
                _ = await db.ExecuteSqlAsync("DROP INDEX unique_case", default);
                _ = await db.ExecuteSqlAsync("DROP INDEX lookup_case", default);
            }

            await using var final = await DatabaseFile.OpenAsync(path, new(), default);
            await Assert.That(await final.ExecuteSqlAsync("INSERT INTO entries VALUES (5,'BETA',7,NULL)", default)).IsEqualTo(1L);
        });

    /// <summary>Renames keep function bindings while a row rewrite rebuilds complete composite projections.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RebindAndRewriteAsync() =>
        WithPathAsync(async path =>
        {
            await using (var db = await DatabaseFile.OpenAsync(path, new(), default))
            {
                await InitializeAsync(db, "LOWER");
                var before = db.Current;
                _ = await db.ExecuteSqlAsync("ALTER TABLE entries RENAME COLUMN label TO title", default);
                _ = await db.ExecuteSqlAsync("ALTER TABLE entries RENAME COLUMN retired TO archived", default);
                _ = await db.ExecuteSqlAsync("ALTER TABLE entries ADD COLUMN payload VARCHAR DEFAULT 'ready'", default);
                await Assert.That(await ReadAsync(db.Current, "SELECT sql FROM reactivedb_indexes() WHERE index_name = 'unique_case'")).IsEqualTo(
                    "CREATE UNIQUE INDEX unique_case ON entries (LOWER(title), code) WHERE archived IS NULL");
                await Assert.That(await ReadAsync(before, UniqueExpressions)).IsEqualTo("LOWER(label), code");
                await Assert.That(async () => await db.ExecuteSqlAsync("INSERT INTO entries(id,title,code) VALUES (4,'ALPHA',7)", default)).Throws<InvalidOperationException>();
                _ = await db.ExecuteSqlAsync("ALTER TABLE entries DROP COLUMN payload", default);
                _ = await db.ExecuteSqlAsync("ALTER TABLE entries ALTER COLUMN title TYPE VARCHAR USING UPPER(title)", default);
                await Assert.That(await ReadAsync(db.Current, "SELECT id FROM entries WHERE LOWER(title) = 'alpha' AND code = 7 AND archived IS NULL")).IsEqualTo("1");
                await db.CheckpointAsync(default);
            }

            await using var restored = await DatabaseFile.OpenAsync(path, new(), default);
            await Assert.That(await ReadAsync(restored.Current, "SELECT expressions FROM reactivedb_indexes() WHERE index_name = 'lookup_case'")).IsEqualTo("LOWER(title)");
            await Assert.That(async () => await restored.ExecuteSqlAsync("INSERT INTO entries(id,title,code) VALUES (4,'ALPHA',7)", default)).Throws<InvalidOperationException>();
        });

    /// <summary>Logical export reconstructs both unique filtered and unfiltered lookup expressions.</summary>
    /// <param name="function">Case operation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("LOWER")]
    [Arguments("UPPER")]
    [Arguments("SQLITE_LOWER")]
    [Arguments("SQLITE_UPPER")]
    public async Task ExportAsync(string function)
    {
        using var root = new TransferRoot();
        var db = root.Database;
        await InitializeAsync(db, function);
        _ = await db.ExecuteSqlAsync("EXPORT DATABASE 'expression_export' (FORMAT JSON)", default);
        var schema = await File.ReadAllTextAsync(Path.Combine(root.Path, "expression_export", "schema.sql"));
        await Assert.That(schema).Contains($"CREATE UNIQUE INDEX unique_case ON entries ({function}(label), code) WHERE retired IS NULL");
        await Assert.That(schema).Contains($"CREATE INDEX lookup_case ON entries ({function}(label))");
        var imported = root.Create();
        _ = await imported.ExecuteSqlAsync("IMPORT DATABASE 'expression_export'", default);
        await VerifyAsync(imported.Current, imported, function);
    }

    /// <summary>Builds overlapping raw values whose active compound expression keys remain distinct.</summary>
    /// <param name="function">Case operation.</param>
    /// <returns>Setup statements.</returns>
    private static string Setup(string function) =>
        "CREATE TABLE entries(id INTEGER PRIMARY KEY, label VARCHAR, code INTEGER, retired INTEGER);"
        + "INSERT INTO entries VALUES (1,'Alpha',7,NULL),(2,'ALPHA',7,1),(3,'alpha',8,NULL);"
        + $"CREATE UNIQUE INDEX unique_case ON entries({function}(label),code) WHERE retired IS NULL;"
        + $"CREATE INDEX lookup_case ON entries({function}(label));";

    /// <summary>Initializes either an in-memory or file-backed executor with independent statements.</summary>
    /// <param name="db">SQL executor.</param>
    /// <param name="function">Case operation.</param>
    /// <returns>Test completion.</returns>
    private static async Task InitializeAsync(ISqlExecutor db, string function)
    {
        foreach (var statement in Setup(function).Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            _ = await db.ExecuteSqlAsync(statement, default);
        }
    }

    /// <summary>Checks reconstructed definitions, lookup values and case-normalized uniqueness.</summary>
    /// <param name="snapshot">Recovered snapshot.</param>
    /// <param name="db">Recovered executor.</param>
    /// <param name="function">Expected case operation.</param>
    /// <returns>Test completion.</returns>
    private static async Task VerifyAsync(DatabaseSnapshot snapshot, ISqlExecutor db, string function)
    {
        await Assert.That(await ReadAsync(snapshot, UniqueExpressions)).IsEqualTo($"{function}(label), code");
        await Assert.That(await ReadAsync(snapshot, $"SELECT id FROM entries WHERE {function}(label) = {function}('alpha') ORDER BY id")).IsEqualTo("1,2,3");
        await Assert.That(await ReadAsync(snapshot, $"SELECT id FROM entries WHERE {function}(label) = {function}('alpha') AND code = 7 AND retired IS NULL")).IsEqualTo("1");
        await Assert.That(async () => await db.ExecuteSqlAsync("INSERT INTO entries VALUES (4,'ALPHA',7,NULL)", default)).Throws<InvalidOperationException>();
    }
}
