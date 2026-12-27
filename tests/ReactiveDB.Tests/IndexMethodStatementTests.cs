// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static ReactiveDB.Tests.SqlCatalogTestHelpers;

namespace ReactiveDB.Tests;

/// <summary>Checks the statements that create, list, rebuild and drop spatial, vector and collated indexes.</summary>
public sealed class IndexMethodStatementTests
{
    /// <summary>A table with one column for each index method, and a view.</summary>
    private const string Setup =
        "CREATE TABLE t (id INTEGER PRIMARY KEY, shape GEOMETRY, e FLOAT[3], name VARCHAR); CREATE VIEW w AS SELECT * FROM t; CREATE INDEX plain ON t (id)";

    /// <summary>Lists the declared indexes.</summary>
    private const string Listing = "SELECT concat(index_name, ' ', is_unique, ' ', sql) FROM reactivedb_indexes() WHERE index_name <> 'plain'";

    /// <summary>A declaration is listed with every option and can be created again from the listed text.</summary>
    /// <param name="sql">Declaration.</param>
    /// <param name="expected">Listed declaration.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("create index i on t using rtree (shape);", "CREATE INDEX i ON t USING RTREE (shape)")]
    [Arguments("CREATE INDEX IF NOT EXISTS i ON main.t USING RTREE(shape)", "CREATE INDEX i ON t USING RTREE (shape)")]
    [Arguments("CREATE INDEX i ON t USING HNSW (e)", "CREATE INDEX i ON t USING HNSW (e) WITH (metric = 'l2', m = 16, ef_construction = 128, ef_search = 64, recall = 0.95, seed = 0)")]
    [Arguments(
        "CREATE INDEX i ON t USING HNSW (e) WITH (METRIC = 'Cosine', M = 8, ef_construction = 32, ef_search = 9, recall = 1, seed = 7)",
        "CREATE INDEX i ON t USING HNSW (e) WITH (metric = 'cosine', m = 8, ef_construction = 32, ef_search = 9, recall = 1, seed = 7)")]
    [Arguments("CREATE INDEX i ON t (name COLLATE NOCASE.NOACCENT)", "CREATE INDEX i ON t (name COLLATE nocase.noaccent)")]
    [Arguments("CREATE INDEX i ON t (name COLLATE de_DE.nocase)", "CREATE INDEX i ON t (name COLLATE de.secondary)")]
    [Arguments("CREATE INDEX \"a b\" ON t USING RTREE (shape)", "CREATE INDEX \"a b\" ON t USING RTREE (shape)")]
    public async Task DeclarationsRoundTrip(string sql, string expected)
    {
        var token = CancellationToken.None;
        var database = new Database();
        await SetupAsync(database, Setup);
        await Assert.That(await database.ExecuteSqlAsync(sql, token)).IsEqualTo(0);
        var listed = await ReadAsync(database.Current, Listing);
        await Assert.That(listed).EndsWith($" False {expected}");
        await Assert.That(await ReadAsync(database.Current, "SELECT index_count FROM reactivedb_tables() WHERE table_name = 't'")).IsEqualTo("3");
        var quoted = expected.Contains('"') ? "\"a b\"" : "i";
        _ = await database.ExecuteSqlAsync($"REINDEX {quoted}", token);
        _ = await database.ExecuteSqlAsync($"DROP INDEX {quoted}", token);
        await Assert.That(await ReadAsync(database.Current, Listing)).IsEmpty();
        _ = await database.ExecuteSqlAsync(expected, token);
        await Assert.That(await ReadAsync(database.Current, Listing)).IsEqualTo(listed);
    }

    /// <summary>Invalid statements report an exact error type and leave the catalog unchanged.</summary>
    /// <param name="sql">Statement.</param>
    /// <param name="error">Error type.</param>
    /// <param name="message">Expected text.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("CREATE UNIQUE INDEX i ON t USING RTREE (shape)", typeof(FormatException), "UNIQUE cannot be combined")]
    [Arguments("CREATE UNIQUE INDEX i ON t (name COLLATE nocase)", typeof(FormatException), "UNIQUE cannot be combined")]
    [Arguments("CREATE INDEX i ON t USING BTREE (id)", typeof(FormatException), "Unsupported index method 'BTREE'")]
    [Arguments("CREATE INDEX i ON t USING RTREE (shape) WITH (m = 4)", typeof(FormatException), "RTREE indexes have no options")]
    [Arguments("CREATE INDEX i ON t USING RTREE (id)", typeof(FormatException), "requires a GEOMETRY column")]
    [Arguments("CREATE INDEX i ON t USING RTREE (missing)", typeof(FormatException), "Unknown column 'missing' in index 'i'")]
    [Arguments("CREATE INDEX i ON t USING HNSW (name)", typeof(FormatException), "requires a fixed-size FLOAT or DOUBLE array")]
    [Arguments("CREATE INDEX i ON t (id COLLATE nocase)", typeof(FormatException), "requires a VARCHAR column")]
    [Arguments("CREATE INDEX i ON t (name COLLATE unknown_rule)", typeof(FormatException), "unknown_rule")]
    [Arguments("CREATE INDEX i ON t USING HNSW (e) WITH ()", typeof(FormatException), "Invalid or repeated vector index option")]
    [Arguments("CREATE INDEX i ON t USING HNSW (e) WITH (m = 4, M = 5)", typeof(FormatException), "Invalid or repeated vector index option 'M = 5'")]
    [Arguments("CREATE INDEX i ON t USING HNSW (e) WITH (size = 4)", typeof(FormatException), "Unknown vector index option 'size'")]
    [Arguments("CREATE INDEX i ON t USING HNSW (e) WITH (metric = 'l3')", typeof(FormatException), "metric requires")]
    [Arguments("CREATE INDEX i ON t USING HNSW (e) WITH (m = 1)", typeof(FormatException), "m requires an integer from 2 to 64")]
    [Arguments("CREATE INDEX i ON t USING HNSW (e) WITH (m = 65)", typeof(FormatException), "m requires an integer from 2 to 64")]
    [Arguments("CREATE INDEX i ON t USING HNSW (e) WITH (m = 'x')", typeof(FormatException), "m requires a nonnegative 32-bit integer")]
    [Arguments("CREATE INDEX i ON t USING HNSW (e) WITH (ef_construction = 15)", typeof(FormatException), "ef_construction requires")]
    [Arguments("CREATE INDEX i ON t USING HNSW (e) WITH (ef_construction = 65537)", typeof(FormatException), "ef_construction requires")]
    [Arguments("CREATE INDEX i ON t USING HNSW (e) WITH (ef_search = 0)", typeof(FormatException), "ef_search requires")]
    [Arguments("CREATE INDEX i ON t USING HNSW (e) WITH (ef_search = 65537)", typeof(FormatException), "ef_search requires")]
    [Arguments("CREATE INDEX i ON t USING HNSW (e) WITH (recall = 0)", typeof(FormatException), "recall requires a number above 0")]
    [Arguments("CREATE INDEX i ON t USING HNSW (e) WITH (recall = 1.5)", typeof(FormatException), "recall requires a number above 0")]
    [Arguments("CREATE INDEX i ON t USING HNSW (e) WITH (recall = 'high')", typeof(FormatException), "recall requires a number.")]
    [Arguments("CREATE INDEX plain ON t USING RTREE (shape)", typeof(InvalidOperationException), "Index 'plain' already exists")]
    [Arguments("CREATE INDEX i ON w USING RTREE (shape)", typeof(FormatException), "Indexes require a SQL-created table")]
    [Arguments("CREATE INDEX i ON missing USING RTREE (shape)", typeof(KeyNotFoundException), "missing")]
    [Arguments("REINDEX i", typeof(KeyNotFoundException), "Unknown index 'i'")]
    [Arguments("REINDEX plain", typeof(FormatException), "REINDEX applies to spatial, vector and collated indexes. 'plain' is always current.")]
    [Arguments("REINDEX", typeof(FormatException), "Expected one table")]
    public async Task InvalidStatementsAreRejected(string sql, Type error, string message)
    {
        var database = new Database();
        await SetupAsync(database, Setup);
        var thrown = await Assert.That(async () => await database.ExecuteSqlAsync(sql, CancellationToken.None)).Throws<Exception>();
        await Assert.That(thrown!.GetType()).IsEqualTo(error);
        await Assert.That(thrown.Message).Contains(message);
        await Assert.That(await ReadAsync(database.Current, Listing)).IsEmpty();
    }

    /// <summary>IF NOT EXISTS keeps the first declaration.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExistingDeclarationIsPreserved()
    {
        var database = new Database();
        await SetupAsync(database, $"{Setup}; CREATE INDEX i ON t USING RTREE (shape); CREATE INDEX IF NOT EXISTS i ON t USING HNSW (e)");
        await Assert.That(await ReadAsync(database.Current, "SELECT method FROM reactivedb_index_methods()")).IsEqualTo("RTREE");
    }

    /// <summary>A failed build leaves no index.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FailedBuildLeavesNoIndex()
    {
        var database = new Database();
        await SetupAsync(database, $"{Setup}; INSERT INTO t VALUES (1, NULL, [0, 0, 0], 'a')");
        _ = await Assert.That(async () => await database.ExecuteSqlAsync("CREATE INDEX i ON t USING HNSW (e) WITH (metric = 'cosine')", CancellationToken.None)).Throws<FormatException>();
        await Assert.That(await ReadAsync(database.Current, Listing)).IsEmpty();
    }

    /// <summary>Schema changes keep the indexes, follow a new column name and reject the loss of an indexed column.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SchemaChangesKeepIndexes()
    {
        const string columns = "SELECT concat(index_name, ' ', expression, ' ', status, ' ', entry_count) FROM reactivedb_index_methods() ORDER BY index_name";
        var database = new Database();
        await SetupAsync(
            database,
            $"{Setup}; INSERT INTO t VALUES (1, 'POINT (1 2)', [1, 2, 3], 'a'); "
            + "CREATE INDEX s ON t USING RTREE (shape); CREATE INDEX v ON t USING HNSW (e); CREATE INDEX c ON t (name COLLATE nocase)");
        await SetupAsync(database, "DROP VIEW w; ALTER TABLE t RENAME COLUMN shape TO area; ALTER TABLE t ADD COLUMN extra INTEGER");
        await Assert.That(await ReadAsync(database.Current, columns)).IsEqualTo("c name COLLATE nocase ready 1,s area ready 1,v e ready 1");
        foreach (var column in new[] { "area", "e", "name" })
        {
            var error = await Assert.That(async () => await database.ExecuteSqlAsync($"ALTER TABLE t DROP COLUMN {column}", CancellationToken.None)).Throws<InvalidOperationException>();
            await Assert.That(error!.Message).Contains("Drop the index");
        }

        _ = await Assert.That(async () => await database.ExecuteSqlAsync("ALTER TABLE t ALTER COLUMN name TYPE INTEGER USING 1", CancellationToken.None)).Throws<Exception>();
        await SetupAsync(database, "DROP INDEX c; ALTER TABLE t DROP COLUMN name");
        await Assert.That(await ReadAsync(database.Current, columns)).IsEqualTo("s area ready 1,v e ready 1");
    }

    /// <summary>Writes with foreign keys and savepoints keep the indexes of a child table correct.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RelatedWritesAndSavepointsAreIndexed()
    {
        const string query = "SELECT id FROM child WHERE name COLLATE nocase = 'A' ORDER BY id";
        var database = new Database();
        await SetupAsync(
            database,
            "CREATE TABLE parent (id INTEGER PRIMARY KEY); INSERT INTO parent VALUES (1), (2); "
            + "CREATE TABLE child (id INTEGER PRIMARY KEY, p INTEGER REFERENCES parent(id), name VARCHAR); CREATE INDEX ci ON child (name COLLATE nocase); "
            + "INSERT INTO child VALUES (1, 1, 'a'), (2, 2, 'A'), (3, 2, 'b'); DELETE FROM child WHERE id = 1; DELETE FROM parent WHERE id = 1");
        await Assert.That(await ReadAsync(database.Current, query)).IsEqualTo("2");
        await SetupAsync(database, "BEGIN; SAVEPOINT s; UPDATE child SET name = 'a' WHERE id = 3; ROLLBACK TO s; INSERT INTO child VALUES (4, 2, 'a'); COMMIT");
        await Assert.That(await ReadAsync(database.Current, query)).IsEqualTo("2,4");
    }

    /// <summary>Generated columns are indexed with their computed values.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task GeneratedColumnsAreIndexed()
    {
        const string text = "SELECT id FROM g WHERE label COLLATE nocase = 'BX'";
        const string near = "SELECT id FROM g ORDER BY e <-> [8, 8] LIMIT 2 APPROXIMATE";
        var database = new Database();
        await SetupAsync(
            database,
            "CREATE TABLE g (id INTEGER, n VARCHAR, label VARCHAR GENERATED ALWAYS AS (n || 'x'), x FLOAT, e FLOAT[2] GENERATED ALWAYS AS ([x, x]::FLOAT[2])); "
            + "CREATE INDEX gl ON g (label COLLATE nocase); CREATE INDEX ge ON g USING HNSW (e); "
            + "INSERT INTO g (id, n, x) VALUES (1, 'a', 1), (2, 'A', 2), (3, NULL, 3); UPDATE g SET n = 'b', x = 9 WHERE id = 1");
        await Assert.That(await IndexMethodTestHelpers.PlanAsync(database.Current, text)).IsEqualTo(IndexMethodTestHelpers.CollatedScan);
        await Assert.That(await IndexMethodTestHelpers.PlanAsync(database.Current, near)).IsEqualTo(IndexMethodTestHelpers.VectorScan);
        await Assert.That(await ReadAsync(database.Current, text)).IsEqualTo("1");
        await Assert.That(await ReadAsync(database.Current, near)).IsEqualTo("1,3");
    }
}
