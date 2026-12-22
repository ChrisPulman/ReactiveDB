// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks compound SQLite constraints after migration.</summary>
public sealed class SqliteCheckLogicTests
{
    /// <summary>Preserves logical operators, membership, range boundaries and SQL unknown on later writes.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ImportedCompoundCheckEnforcesWrites()
    {
        const string ddl = "CREATE TABLE readings (id INTEGER PRIMARY KEY, value INTEGER, label TEXT, "
            + "CHECK (NOT (value NOT IN (10, 20) AND label IS NULL) OR value BETWEEN -2 AND 2))";
        await using var stream = SqliteCheckFixture.Open(ddl);
        await using var source = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        var destination = new Database();
        var result = await SqliteMigration.ImportTablesAsync(destination, source, ["readings"], 1, CancellationToken.None);
        const long sourceRows = 2;
        await Assert.That(result.Rows).IsEqualTo(sourceRows);

        // Membership, a non-null label, both inclusive boundaries, and UNKNOWN all pass CHECK.
        _ = await destination.ExecuteSqlAsync("INSERT INTO readings VALUES (3, 10, NULL), (4, 20, NULL)", CancellationToken.None);
        _ = await destination.ExecuteSqlAsync("INSERT INTO readings VALUES (5, 30, 'ok'), (6, -2, NULL), (7, 2, NULL), (8, NULL, NULL)", CancellationToken.None);
        var before = destination.Current;
        await Assert.That(async () => await destination.ExecuteSqlAsync("INSERT INTO readings VALUES (9, -3, NULL)", CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(async () => await destination.ExecuteSqlAsync("INSERT INTO readings VALUES (9, 3, NULL)", CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(async () => await destination.ExecuteSqlAsync("UPDATE readings SET label = NULL WHERE id = 5", CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(destination.Current).IsSameReferenceAs(before);

        var rows = await destination.Current.QuerySql("SELECT id, label FROM readings ORDER BY id", CancellationToken.None).ToArrayAsync();
        const int expectedRows = 8;
        await Assert.That(rows.Length).IsEqualTo(expectedRows);
        await Assert.That(rows[4]["label"]).IsEqualTo("ok");
        await Assert.That(rows[7]["label"]).IsNull();
    }

    /// <summary>Compares signed endpoints without rounding their neighboring values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SignedExtremesRemainDistinct()
    {
        const string ddl = "CREATE TABLE readings (id INTEGER PRIMARY KEY, value INTEGER, label TEXT, "
            + "CHECK (value NOT IN (-9223372036854775808, 9223372036854775807)))";
        await using var stream = SqliteCheckFixture.Open(ddl);
        await using var source = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        var db = new Database();
        _ = await SqliteMigration.ImportTablesAsync(db, source, ["readings"], 1, CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO readings VALUES (3, -9223372036854775807, NULL), (4, 9223372036854775806, NULL)", CancellationToken.None);
        await Assert.That(async () => await db.ExecuteSqlAsync("INSERT INTO readings VALUES (5, -9223372036854775808, NULL)", CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(async () => await db.ExecuteSqlAsync("INSERT INTO readings VALUES (6, 9223372036854775807, NULL)", CancellationToken.None)).Throws<InvalidOperationException>();
    }
}
