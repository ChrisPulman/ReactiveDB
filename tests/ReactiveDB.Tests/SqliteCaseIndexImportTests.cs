// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks safe SQLite ASCII case index translation and storage gates.</summary>
public sealed class SqliteCaseIndexImportTests
{
    /// <summary>Recognizes only declared text case terms, including composite and guarded forms.</summary>
    /// <param name="terms">Source index terms and optional predicate.</param>
    /// <param name="expected">Translated fields.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("trim(label))", "SQLITE_TRIM(label)")]
    [Arguments("LTRIM(label))", "SQLITE_LTRIM(label)")]
    [Arguments("rtrim(label))", "SQLITE_RTRIM(label)")]
    [Arguments("lower(label))", "SQLITE_LOWER(label)")]
    [Arguments("UPPER([label]) DESC)", "SQLITE_UPPER(label)")]
    [Arguments("id, (lower((label))) COLLATE BINARY, upper(label))", "id|SQLITE_LOWER(label)|SQLITE_UPPER(label)")]
    [Arguments("lower(label)) WHERE flag IS NULL", "SQLITE_LOWER(label)")]
    [Arguments("upper(label)) WHERE flag = 1", "SQLITE_UPPER(label)")]
    [Arguments("lower(label)) WHERE label IS NOT NULL", "SQLITE_LOWER(label)")]
    public async Task Translate(string terms, string expected)
    {
        var info = SqliteTableInfo.Parse("CREATE TABLE items (id INTEGER, label TEXT COLLATE NOCASE, flag INTEGER)");
        var entry = Entry(terms);
        var accepted = SqliteImportIndex.TryPlan(entry, out var columns, out _, out var guard, SqliteImportIndexes.NonBinaryColumns(info), info);
        await Assert.That(accepted).IsTrue();
        await Assert.That(string.Join('|', columns)).IsEqualTo(expected);
        await Assert.That(guard is not null).IsEqualTo(terms.Contains("flag", StringComparison.Ordinal));
    }

    /// <summary>Rejects unsupported function arguments, syntax and source affinities.</summary>
    /// <param name="terms">Unsupported source expression.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("lower(id))")]
    [Arguments("lower(missing))")]
    [Arguments("lower('label'))")]
    [Arguments("lower(NULL))")]
    [Arguments("lower())")]
    [Arguments("lower(label, label))")]
    [Arguments("lower(upper(label)))")]
    [Arguments("lower(label || 'x'))")]
    [Arguments("lower(label) COLLATE NOCASE)")]
    [Arguments("lower(label COLLATE NOCASE))")]
    [Arguments("lower(label), LOWER(label))")]
    [Arguments("\"lower\"(label))")]
    [Arguments("trim(label, 'X'))")]
    [Arguments("abs(label))")]
    [Arguments("lower(label)) WHERE missing IS NULL")]
    public async Task Reject(string terms)
    {
        var info = SqliteTableInfo.Parse("CREATE TABLE items (id INTEGER, label TEXT)");
        await Assert.That(SqliteImportIndex.TryRead(Entry(terms), out _, out _, null, info)).IsFalse();
    }

    /// <summary>Requires schema proof and retains quoted ordinary identifiers.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SchemaProof()
    {
        await Assert.That(SqliteImportIndex.TryRead(Entry("lower(label))"), out _, out _)).IsFalse();
        var info = SqliteTableInfo.Parse("CREATE TABLE items (\"lower(label)\" TEXT, label TEXT)");
        await Assert.That(SqliteImportIndex.TryRead(Entry("\"lower(label)\")"), out var fields, out _, null, info)).IsTrue();
        await Assert.That(fields[0]).IsEqualTo("lower(label)");
    }

    /// <summary>Rejects observed nontext storage under strict policy and skips it otherwise.</summary>
    /// <param name="storage">Profiled destination storage.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("BIGINT")]
    [Arguments("DOUBLE")]
    [Arguments("JSON")]
    public async Task StorageGate(string storage)
    {
        var table = new SqlTable($"label {storage}");
        var indexes = new List<SqliteImportIndexes.IndexPlan> { new(Entry("lower(label))"), ["SQLITE_LOWER(label)"], false, null) };
        var targets = new Dictionary<string, SqlTable> { ["items"] = table };
        SqliteImportIndexes.Apply(indexes, targets, CancellationToken.None);
        await Assert.That(table.Lookups).IsEmpty();
        await Assert.That(() => SqliteImportIndexes.Apply(indexes, targets, CancellationToken.None, SqliteIndexImportMode.RequireAll)).Throws<NotSupportedException>();
        await Assert.That(SqliteTextIndexTerm.Supports(["SQLITE_LOWER(missing)"], table)).IsFalse();
        await Assert.That(SqliteTextIndexTerm.Supports(["SQLITE_UPPER(label)"], new("label VARCHAR"))).IsTrue();
    }

    /// <summary>Previews and migrates an independent SQLite expression fixture.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MigrateAsync()
    {
        await using var bytes = new MemoryStream(SqliteSkippedIndexTests.Fixture());
        await using var source = await SqliteSnapshot.OpenAsync(bytes, true, CancellationToken.None);
        var preview = await SqliteMigration.InspectIndexesAsync(source, ["expressions"], CancellationToken.None);
        await Assert.That(preview.Count).IsEqualTo(1);
        await Assert.That(preview[0].CanRebuild).IsTrue();
        var database = new Database();
        _ = await SqliteMigration.ImportTablesAsync(database, source, ["expressions"], 1, SqliteIndexImportMode.RequireAll, CancellationToken.None);
        await Assert.That(async () => await database.ExecuteSqlAsync("INSERT INTO expressions VALUES ('one')", CancellationToken.None)).Throws<InvalidOperationException>();
    }

    /// <summary>Creates a catalog-consistent explicit source definition.</summary>
    /// <param name="terms">Terms including the final list delimiter.</param>
    /// <returns>Source catalog entry.</returns>
    private static SqliteSchemaEntry Entry(string terms) => new("index", "ix", "items", 1, $"CREATE INDEX ix ON items ({terms}");
}
