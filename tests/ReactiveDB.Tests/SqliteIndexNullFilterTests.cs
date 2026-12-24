// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static ReactiveDB.Tests.SqlCatalogTestHelpers;

namespace ReactiveDB.Tests;

/// <summary>Verifies the equivalence of SQLite non-null guards and destination key projection.</summary>
public sealed class SqliteIndexNullFilterTests
{
    /// <summary>Only predicates true for all populated tuples qualify.</summary>
    /// <param name="predicate">Source filter.</param>
    /// <param name="expected">Whether the definition should be accepted.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("a IS NOT NULL", true)]
    [Arguments("a NOT NULL AND b NOTNULL", true)]
    [Arguments("((a) IS DISTINCT FROM NULL OR ([B] NOTNULL))", true)]
    [Arguments("((a IS NOT NULL) AND ((b) NOTNULL OR a NOT NULL));", true)]
    [Arguments("b IS NULL", false)]
    [Arguments("b IS NOT 0", false)]
    [Arguments("a IS NOT NULL OR c IS NOT NULL", false)]
    [Arguments("a IS NOT NULL AND b > 1", false)]
    [Arguments("NULL IS NOT NULL", false)]
    [Arguments("(a IS NOT NULL", false)]
    [Arguments("a NOTNULL)", false)]
    [Arguments("(a IS NOT NULL AND b) NOTNULL", false)]
    [Arguments("a NOTNULL OR", false)]
    [Arguments("a NOTNULL; SELECT 1", false)]
    public async Task GuardedKeys(string predicate, bool expected)
    {
        var entry = Entry($"CREATE UNIQUE INDEX ix ON t(a,b) WHERE {predicate}");
        var accepted = SqliteImportIndex.TryRead(entry, out var columns, out var unique);
        await Assert.That(accepted).IsEqualTo(expected);
        await Assert.That(unique).IsEqualTo(expected);
        await Assert.That(columns.Length != 0).IsEqualTo(expected);
    }

    /// <summary>Limit nesting before interpreting an untrusted schema.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NestingLimit()
    {
        const int depth = SqliteFunctionScope.MaximumNodes + 1;
        var sql = $"CREATE INDEX ix ON t(a) WHERE {new string('(', depth)}a NOTNULL{new string(')', depth)}";
        var entry = Entry(sql);
        await Assert.That(SqliteImportIndex.TryRead(entry, out _, out _)).IsFalse();
    }

    /// <summary>SQLite boolean tokens bind as columns only if a matching column exists.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task BooleanLiteral()
    {
        var entry = Entry("CREATE INDEX ix ON t(TRUE COLLATE NOCASE COLLATE BINARY)");
        var missing = SqliteTableInfo.Parse("CREATE TABLE t(a INTEGER)");
        var present = SqliteTableInfo.Parse("CREATE TABLE t(a INTEGER, [true] TEXT)");
        await Assert.That(SqliteImportIndex.TryRead(entry, out _, out _, tableInfo: missing)).IsFalse();
        await Assert.That(SqliteImportIndex.TryRead(entry, out _, out _, tableInfo: present)).IsTrue();
    }

    /// <summary>Strict migration retains both access paths and rejects only duplicate complete tuples.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NullKeysRemainRepeatable()
    {
        const string point = "SELECT id FROM samples WHERE device = 'one' AND tick = 2";
        const string range = "SELECT id FROM samples WHERE tick = 2 ORDER BY id";
        var token = CancellationToken.None;
        await using var stream = new MemoryStream(SqliteNullGuardFixture.Data());
        await using var source = await SqliteSnapshot.OpenAsync(stream, true, token);
        var database = new Database();
        _ = await SqliteMigration.ImportTablesAsync(database, source, [], 1, SqliteIndexImportMode.RequireAll, token);
        await Assert.That(await SqlVectorizedFixture.PlanAsync(database, $"EXPLAIN {point}", "scan")).IsEqualTo("unique index");
        await Assert.That(await SqlVectorizedFixture.PlanAsync(database, $"EXPLAIN {range}", "scan")).IsEqualTo("lookup index");
        await Assert.That(await ReadAsync(database.Current, range)).IsEqualTo("1,4,5");
        _ = await database.ExecuteSqlAsync("INSERT INTO samples VALUES (6,'one',NULL)", token);
        var before = database.Current;
        await Assert.That(async () => await database.ExecuteSqlAsync("UPDATE samples SET tick = 2 WHERE id = 6", token)).Throws<InvalidOperationException>();
        await Assert.That(database.Current).IsSameReferenceAs(before);
        _ = await database.ExecuteSqlAsync("UPDATE samples SET tick = NULL WHERE id = 1", token);
        _ = await database.ExecuteSqlAsync("UPDATE samples SET tick = 2 WHERE id = 6", token);
        await Assert.That(await ReadAsync(database.Current, point)).IsEqualTo("6");
        await Assert.That(await ReadAsync(before, point)).IsEqualTo("1");
    }

    /// <summary>Rejects literals, unknown fields and compound predicates without weakening the index.</summary>
    /// <param name="predicate">Untranslatable membership condition.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("NULL IS NULL")]
    [Arguments("'archived' IS NULL")]
    [Arguments("absent IS NULL")]
    [Arguments("archived IS NOT TRUE")]
    [Arguments("archived IS NULL OR a IS NULL")]
    [Arguments("archived")]
    public async Task InvalidMembershipAsync(string predicate)
    {
        var entry = Entry($"CREATE INDEX ix ON t(a) WHERE {predicate}");
        var table = SqliteTableInfo.Parse("CREATE TABLE t(a INTEGER, archived INTEGER, [null] TEXT)");
        await Assert.That(SqliteImportIndex.TryRead(entry, out _, out _, tableInfo: table)).IsFalse();
    }

    /// <summary>Creates the source catalog entry for the supplied definition.</summary>
    /// <param name="sql">Index declaration.</param>
    /// <returns>Source index.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static SqliteSchemaEntry Entry(string sql) => new("index", "ix", "t", 1, sql);
}
