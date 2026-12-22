// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies null-safe numeric identity constraints on imported SQLite tables.</summary>
public sealed class SqliteNumericCheckIdentityWriteTests
{
    /// <summary>Imported row count.</summary>
    private const int OriginalCount = 2;

    /// <summary>Count after valid writes.</summary>
    private const int UpdatedCount = 4;

    /// <summary>Numeric nonidentity accepts NULL and rejects equal values atomically.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ImportedNumericNonidentityEnforcesWrites()
    {
        const string ddl = "CREATE TABLE readings (id INTEGER PRIMARY KEY, value INTEGER, label TEXT, CHECK (value IS NOT id))";
        await using var stream = SqliteCheckFixture.Open(ddl);
        await using var source = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        var db = new Database();
        _ = await SqliteMigration.ImportTablesAsync(db, source, ["readings"], 1, CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO readings VALUES (3, NULL, NULL), (4, 40, NULL)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("UPDATE readings SET value = NULL WHERE id = 4", CancellationToken.None);
        var before = db.Current;
        await Assert.That(async () => await db.ExecuteSqlAsync("INSERT INTO readings VALUES (5, 5, NULL)", CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(db.Current).IsSameReferenceAs(before);
        await Assert.That(async () => await db.ExecuteSqlAsync("UPDATE readings SET value = id WHERE id = 3", CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(db.Current).IsSameReferenceAs(before);
        var rows = await db.Current.QuerySql("SELECT value FROM readings WHERE id >= 3 ORDER BY id", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(OriginalCount);
        await Assert.That(rows[0]["value"]).IsNull();
        await Assert.That(rows[1]["value"]).IsNull();
    }

    /// <summary>Identity with a non-null id makes the nullable branch false, rather than unknown.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ImportedNumericIdentityRejectsNullWrites()
    {
        const string ddl = "CREATE TABLE readings (id INTEGER PRIMARY KEY, value INTEGER, label TEXT, CHECK (value IS NOT NULL OR value IS id))";
        await using var stream = SqliteCheckFixture.Open(ddl);
        await using var source = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        var db = new Database();
        _ = await SqliteMigration.ImportTablesAsync(db, source, ["readings"], 1, CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO readings VALUES (3, 3, NULL), (4, 40, NULL)", CancellationToken.None);
        var before = db.Current;
        await Assert.That(async () => await db.ExecuteSqlAsync("INSERT INTO readings VALUES (5, NULL, NULL)", CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(db.Current).IsSameReferenceAs(before);
        await Assert.That(async () => await db.ExecuteSqlAsync("UPDATE readings SET value = NULL WHERE id = 3", CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(db.Current).IsSameReferenceAs(before);
        var rows = await db.Current.QuerySql("SELECT id FROM readings ORDER BY id", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(UpdatedCount);
    }
}
