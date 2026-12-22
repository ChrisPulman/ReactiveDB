// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks write enforcement of an imported SQLite column constraint.</summary>
public sealed class SqliteNumericCheckRangeWriteTests
{
    /// <summary>Third reading identifier.</summary>
    private const long ThirdId = 3L;

    /// <summary>Measurement column.</summary>
    private const string Reading = "value";

    /// <summary>Inclusive upper endpoint.</summary>
    private const int Upper = 20;

    /// <summary>Source row count.</summary>
    private const int SourceRows = 2;

    /// <summary>Expected rows after inserts.</summary>
    private const int FinalRows = 5;

    /// <summary>SQLite table with a named inline integer range constraint.</summary>
    private const string Ddl = "CREATE TABLE readings (id INTEGER PRIMARY KEY, value INTEGER CONSTRAINT value_range CHECK (value BETWEEN id AND 20), label TEXT)";

    /// <summary>Rejects out-of-range inserts without changing imported rows and accepts bounds and null.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ImportedCheckEnforcesInserts()
    {
        var db = await SqliteNumericCheckPlan.ImportAsync(Ddl);
        var before = db.Current;

        await Assert.That(async () => await db.ExecuteSqlAsync("INSERT INTO readings VALUES (3, 2, 'bad')", CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(async () => await db.ExecuteSqlAsync("INSERT INTO readings VALUES (3, 21, 'bad')", CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(async () => await db.ExecuteSqlAsync("INSERT INTO readings VALUES (3, 3, 'valid'), (4, 21, 'bad')", CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(db.Current).IsSameReferenceAs(before);
        await SqliteNumericCheckPlan.AssertOriginalRowsAsync(db);

        _ = await db.ExecuteSqlAsync("INSERT INTO readings VALUES (3, 3, 'low'), (4, 20, 'high'), (5, NULL, 'null')", CancellationToken.None);
        var rows = await db.Current.QuerySql("SELECT id, value FROM readings ORDER BY id", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(FinalRows);
        await Assert.That(Convert.ToInt64(rows[2][Reading])).IsEqualTo(ThirdId);
        await Assert.That(Convert.ToInt64(rows[3][Reading])).IsEqualTo((long)Upper);
        await Assert.That(rows[4][Reading]).IsNull();
    }

    /// <summary>Rejects invalid updates atomically and accepts bounds and null.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ImportedCheckEnforcesUpdates()
    {
        var db = await SqliteNumericCheckPlan.ImportAsync(Ddl);
        var before = db.Current;

        await Assert.That(async () => await db.ExecuteSqlAsync("UPDATE readings SET value = 0 WHERE id = 1", CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(async () => await db.ExecuteSqlAsync("UPDATE readings SET value = 21 WHERE id = 2", CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(async () => await db.ExecuteSqlAsync("UPDATE readings SET value = value + 1", CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(db.Current).IsSameReferenceAs(before);
        await SqliteNumericCheckPlan.AssertOriginalRowsAsync(db);

        _ = await db.ExecuteSqlAsync("UPDATE readings SET value = 1 WHERE id = 1", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("UPDATE readings SET value = 20 WHERE id = 2", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("UPDATE readings SET value = NULL WHERE id = 1", CancellationToken.None);
        var rows = await db.Current.QuerySql("SELECT id, value FROM readings ORDER BY id", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(SourceRows);
        await Assert.That(rows[0][Reading]).IsNull();
        await Assert.That(Convert.ToInt64(rows[1][Reading])).IsEqualTo((long)Upper);
    }
}
