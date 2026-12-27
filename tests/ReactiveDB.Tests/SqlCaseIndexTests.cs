// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static ReactiveDB.Tests.SqlCatalogTestHelpers;

namespace ReactiveDB.Tests;

/// <summary>Verifies expression keys, lookup eligibility and uniqueness across snapshot changes.</summary>
public sealed class SqlCaseIndexTests
{
    /// <summary>Raw and transformed predicates never probe the wrong key space.</summary>
    /// <param name="filter">Predicate.</param>
    /// <param name="scan">Expected scan strategy.</param>
    /// <param name="ids">Matching identifiers.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("label = 'AÉ'", "sequential", "1")]
    [Arguments("label IN ('AÉ','aé')", "sequential", "1,2")]
    [Arguments("LOWER(label) = 'aé'", "lookup index", "1,2")]
    [Arguments("sQlItE_LoWeR(label) = 'aÉ'", "unique index", "1")]
    [Arguments("sqlite_lower(label) = 'aé'", "unique index", "2")]
    [Arguments("sqlite_upper(label) = 'Aé'", "sequential", "2")]
    [Arguments("UPPER(label) = 'AÉ' AND id > 1", "lookup index", "2")]
    [Arguments("LOWER(label) = 'aÉ'", "lookup index", "")]
    [Arguments("label IS NULL", "sequential", "3,4")]
    public async Task ExactProbes(string filter, string scan, string ids)
    {
        var db = await CreateAsync();
        var sql = $"SELECT id FROM sensors WHERE {filter} ORDER BY id";
        await Assert.That(await ReadAsync(db.Current, sql)).IsEqualTo(ids);
        await Assert.That(await SqlVectorizedFixture.PlanAsync(db, $"EXPLAIN {sql}", "scan")).IsEqualTo(scan);
    }

    /// <summary>Trim keys preserve the dialect-specific handling of Unicode space separators.</summary>
    /// <param name="function">Native or SQLite trim spelling.</param>
    /// <param name="expected">Expected matching labels by row identifier.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("TRIM", "1,2,3,4,5")]
    [Arguments("LTRIM", "1,2,4")]
    [Arguments("RTRIM", "1,3,5")]
    [Arguments("SQLITE_TRIM", "1,2,3")]
    [Arguments("SQLITE_LTRIM", "1,2")]
    [Arguments("SQLITE_RTRIM", "1,3")]
    public async Task TrimKeys(string function, string expected)
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE sensors(id INTEGER, label TEXT)", token);
        _ = await db.ExecuteSqlAsync("INSERT INTO sensors VALUES (1,'a'),(2,' a'),(3,'a '),(4,'\u00A0a'),(5,'a\u00A0'),(6,NULL)", token);
        var sql = $"SELECT id FROM sensors WHERE {function}(label) = 'a' ORDER BY id";
        await Assert.That(await ReadAsync(db.Current, sql)).IsEqualTo(expected);
        _ = await db.ExecuteSqlAsync($"CREATE INDEX by_label ON sensors({function}(label))", token);
        await Assert.That(await ReadAsync(db.Current, sql)).IsEqualTo(expected);
        await Assert.That(await SqlVectorizedFixture.PlanAsync(db, $"EXPLAIN {sql}", "scan")).IsEqualTo("lookup index");
    }

    /// <summary>Compound keys can use the same source twice with different operations.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CompositeKeys()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE sensors(id INTEGER, label TEXT)", token);
        _ = await db.ExecuteSqlAsync("INSERT INTO sensors VALUES(1,'A'),(2,'a'),(3,NULL)", token);
        _ = await db.ExecuteSqlAsync("CREATE INDEX variants ON sensors ( lower ( label ) , label ) WHERE id IS NOT NULL", token);
        _ = await db.ExecuteSqlAsync("ANALYZE sensors", token);
        const string query = "SELECT id FROM sensors WHERE label = 'A' AND LOWER(label) = 'a' AND id IS NOT NULL";
        await Assert.That(await ReadAsync(db.Current, query)).IsEqualTo("1");
        await Assert.That(await SqlVectorizedFixture.PlanAsync(db, $"EXPLAIN {query}", "scan_index")).IsEqualTo("variants (LOWER(label), label)");
        const string raw = "SELECT id FROM sensors WHERE label = 'A' AND id IS NOT NULL";
        await Assert.That(await ReadAsync(db.Current, raw)).IsEqualTo("1");
        await Assert.That(await SqlVectorizedFixture.PlanAsync(db, $"EXPLAIN {raw}", "scan")).IsEqualTo("sequential");
    }

    /// <summary>Automatic conflict handling evaluates the expression but plain targets do not match it.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ChangeKeys()
    {
        var db = await CreateAsync();
        var token = CancellationToken.None;
        var snapshot = db.Current;
        const string query = "SELECT id FROM sensors WHERE SQLITE_LOWER(label) = 'aÉ'";
        const string insert = "INSERT INTO sensors VALUES (5,'aÉ')";
        await Assert.That(async () => await db.ExecuteSqlAsync(insert, token)).Throws<InvalidOperationException>();
        await Assert.That(async () => await db.ExecuteSqlAsync($"{insert} ON CONFLICT(label) DO NOTHING", token)).Throws<FormatException>();
        _ = await db.ExecuteSqlAsync($"{insert} ON CONFLICT DO NOTHING", token);
        _ = await db.ExecuteSqlAsync("UPDATE sensors SET label = 'X' WHERE id = 1", token);
        _ = await db.ExecuteSqlAsync(insert, token);
        await Assert.That(await ReadAsync(snapshot, query)).IsEqualTo("1");
        await Assert.That(await ReadAsync(db.Current, query)).IsEqualTo("5");
        _ = await db.ExecuteSqlAsync("DELETE FROM sensors WHERE id = 5", token);
        await Assert.That(await ReadAsync(db.Current, query)).IsEqualTo(string.Empty);
    }

    /// <summary>Unknown columns and nontext scalars cannot use a case index.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectInexactPredicates()
    {
        var table = new SqlTable("id INTEGER, label VARCHAR");
        await Assert.That(SqlPredicateTerms.Bind(table.Layout, "t", "UPPER(id) = '1'")).IsNull();
        await Assert.That(SqlPredicateTerms.Bind(table.Layout, "t", "lower(missing) = 'a'")).IsNull();
    }

    /// <summary>Invalid and duplicate terms fail before publication.</summary>
    /// <param name="fields">Malformed terms.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("unknown(label)")]
    [Arguments("upper(id)")]
    [Arguments("lower(missing)")]
    [Arguments("lower(label), LOWER (label)")]
    public async Task InvalidKeys(string fields)
    {
        var db = await CreateAsync();
        await Assert.That(async () => await db.ExecuteSqlAsync($"CREATE INDEX invalid ON sensors({fields})", CancellationToken.None)).Throws<FormatException>();
    }

    /// <summary>Builds a fixture with Unicode collisions and incomplete keys.</summary>
    /// <returns>Database with maintained projections.</returns>
    private static async Task<Database> CreateAsync()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE sensors(id INTEGER PRIMARY KEY, label VARCHAR)", token);
        _ = await db.ExecuteSqlAsync("INSERT INTO sensors VALUES (1,'AÉ'),(2,'aé'),(3,NULL),(4,NULL)", token);
        _ = await db.ExecuteSqlAsync("CREATE UNIQUE INDEX exact_label ON sensors(SQLITE_LOWER(label))", token);
        _ = await db.ExecuteSqlAsync("CREATE INDEX folded ON sensors(LOWER(label))", token);
        _ = await db.ExecuteSqlAsync("CREATE INDEX capitals ON sensors(UPPER(label))", token);
        return db;
    }
}
