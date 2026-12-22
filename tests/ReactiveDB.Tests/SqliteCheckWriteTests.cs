// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks write enforcement of an imported SQLite column constraint.</summary>
public sealed class SqliteCheckWriteTests
{
    /// <summary>Measurement column.</summary>
    private const string Reading = "value";

    /// <summary>Inclusive upper endpoint.</summary>
    private const int Upper = 20;

    /// <summary>First reading.</summary>
    private const int Initial = 10;

    /// <summary>Source row count.</summary>
    private const int SourceRows = 2;

    /// <summary>Expected rows after inserts.</summary>
    private const int FinalRows = 5;

    /// <summary>SQLite table with a named inline integer range constraint.</summary>
    private const string Ddl = "CREATE TABLE readings (id INTEGER PRIMARY KEY, value INTEGER CONSTRAINT value_range CHECK (value >= 0 AND value <= 20), label TEXT)";

    /// <summary>Rejects out-of-range inserts without changing imported rows and accepts bounds and null.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ImportedCheckEnforcesInserts()
    {
        var db = await ImportAsync();
        var before = db.Current;

        await Assert.That(async () => await db.ExecuteSqlAsync("INSERT INTO readings VALUES (3, -1, 'bad')", CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(async () => await db.ExecuteSqlAsync("INSERT INTO readings VALUES (3, 21, 'bad')", CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(async () => await db.ExecuteSqlAsync("INSERT INTO readings VALUES (3, 0, 'valid'), (4, 21, 'bad')", CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(db.Current).IsSameReferenceAs(before);
        await AssertOriginalRowsAsync(db);

        _ = await db.ExecuteSqlAsync("INSERT INTO readings VALUES (3, 0, 'low'), (4, 20, 'high'), (5, NULL, 'null')", CancellationToken.None);
        var rows = await db.Current.QuerySql("SELECT id, value FROM readings ORDER BY id", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(FinalRows);
        await Assert.That(Convert.ToInt64(rows[2][Reading])).IsEqualTo(0L);
        await Assert.That(Convert.ToInt64(rows[3][Reading])).IsEqualTo((long)Upper);
        await Assert.That(rows[4][Reading]).IsNull();
    }

    /// <summary>Rejects invalid updates atomically and accepts bounds and null.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ImportedCheckEnforcesUpdates()
    {
        var db = await ImportAsync();
        var before = db.Current;

        await Assert.That(async () => await db.ExecuteSqlAsync("UPDATE readings SET value = -1 WHERE id = 1", CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(async () => await db.ExecuteSqlAsync("UPDATE readings SET value = 21 WHERE id = 2", CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(async () => await db.ExecuteSqlAsync("UPDATE readings SET value = value + 1", CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(db.Current).IsSameReferenceAs(before);
        await AssertOriginalRowsAsync(db);

        _ = await db.ExecuteSqlAsync("UPDATE readings SET value = 0 WHERE id = 1", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("UPDATE readings SET value = 20 WHERE id = 2", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("UPDATE readings SET value = NULL WHERE id = 1", CancellationToken.None);
        var rows = await db.Current.QuerySql("SELECT id, value FROM readings ORDER BY id", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(SourceRows);
        await Assert.That(rows[0][Reading]).IsNull();
        await Assert.That(Convert.ToInt64(rows[1][Reading])).IsEqualTo((long)Upper);
    }

    /// <summary>Imports the SQLite fixture into a new destination.</summary>
    /// <returns>The imported database.</returns>
    private static async Task<Database> ImportAsync()
    {
        await using var stream = SqliteCheckFixture.Open(Ddl);
        await using var source = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        var db = new Database();
        var result = await SqliteMigration.ImportTablesAsync(db, source, ["readings"], 1, CancellationToken.None);
        await Assert.That(result.Rows).IsEqualTo((long)SourceRows);
        return db;
    }

    /// <summary>Checks all fields of the original rows after rejected writes.</summary>
    /// <param name="db">Imported database.</param>
    /// <returns>Test completion.</returns>
    private static async Task AssertOriginalRowsAsync(Database db)
    {
        var rows = await db.Current.QuerySql("SELECT id, value, label FROM readings ORDER BY id", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(SourceRows);
        await Assert.That(Convert.ToInt64(rows[0]["id"])).IsEqualTo(1L);
        await Assert.That(Convert.ToInt64(rows[0][Reading])).IsEqualTo((long)Initial);
        await Assert.That(rows[0]["label"]).IsEqualTo("a");
        await Assert.That(Convert.ToInt64(rows[1]["id"])).IsEqualTo((long)SourceRows);
        await Assert.That(Convert.ToInt64(rows[1][Reading])).IsEqualTo((long)Upper);
        await Assert.That(rows[1]["label"]).IsNull();
    }
}
