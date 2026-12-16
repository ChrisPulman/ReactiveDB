// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Validates SQL table CHECK constraints.</summary>
public sealed class SqlCheckTests
{
    /// <summary>Shared SQL column.</summary>
    private const string Amount = "amount";

    /// <summary>First row amount used for rollback verification.</summary>
    private const int Three = 3;

    /// <summary>Checks defaults, multiple constraints, quoted text and SQL unknown values.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ConstraintsAndNulls()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync(
            "CREATE TABLE checks (id INT PRIMARY KEY, amount INT NOT NULL DEFAULT 1 CHECK (amount > 0) CHECK (amount < 10), "
            + "note TEXT CHECK (note <> 'bad, (value)''s'), upper_bound INT, CHECK ((amount <= upper_bound) OR (upper_bound IS NULL)))",
            CancellationToken.None);

        var defaults = await db.ExecuteReturningAsync("INSERT INTO checks (id) VALUES (1) RETURNING *", CancellationToken.None);
        await Assert.That(defaults[0][Amount]).IsEqualTo(1);
        await Assert.That(defaults[0]["note"]).IsNull();
        _ = await db.ExecuteSqlAsync("INSERT INTO checks VALUES (2, 2, 'fine', 2)", CancellationToken.None);

        var before = db.Current;
        await Assert.That(async () => await db.ExecuteSqlAsync("INSERT INTO checks VALUES (3, 0, NULL, NULL)", CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(async () => await db.ExecuteSqlAsync("INSERT INTO checks VALUES (3, 10, NULL, NULL)", CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(async () => await db.ExecuteSqlAsync("INSERT INTO checks VALUES (3, 1, 'bad, (value)''s', NULL)", CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(async () => await db.ExecuteSqlAsync("INSERT INTO checks VALUES (3, 2, NULL, 1)", CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(db.Current).IsSameReferenceAs(before);
    }

    /// <summary>Rejects invalid updates and rolls back all rows of a failed statement.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task FailedBatchAndUpdateRollBack()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE checks (id INT PRIMARY KEY, amount INT CHECK (amount > 0))", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO checks VALUES (1, 3), (2, 1)", CancellationToken.None);
        var before = db.Current;

        await Assert.That(async () => await db.ExecuteSqlAsync("INSERT INTO checks VALUES (3, 1), (4, 0)", CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(db.Current).IsSameReferenceAs(before);
        await Assert.That(async () => await db.ExecuteSqlAsync("UPDATE checks SET amount = amount - 2", CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(db.Current).IsSameReferenceAs(before);

        var rows = await db.Current.QuerySql("SELECT id, amount FROM checks ORDER BY id", CancellationToken.None).ToArrayAsync();
        const int two = 2;
        await Assert.That(rows.Length).IsEqualTo(two);
        await Assert.That(rows[0][Amount]).IsEqualTo(Three);
        await Assert.That(rows[1][Amount]).IsEqualTo(1);
    }

    /// <summary>Rejects invalid conflict replacements without retaining earlier inserted rows.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task FailedConflictReplacementRollsBack()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE checks (id INT PRIMARY KEY, amount INT CHECK (amount > 0))", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO checks VALUES (1, 1)", CancellationToken.None);
        var before = db.Current;

        await Assert.That(async () => await db.ExecuteSqlAsync(
            "INSERT OR REPLACE INTO checks VALUES (2, 1), (1, 0)",
            CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(db.Current).IsSameReferenceAs(before);
        await Assert.That(async () => await db.ExecuteSqlAsync(
            "INSERT INTO checks VALUES (2, 1), (1, 1) ON CONFLICT DO UPDATE SET amount = 0",
            CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(db.Current).IsSameReferenceAs(before);
        var rows = await db.Current.QuerySql("SELECT id, amount FROM checks", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0][Amount]).IsEqualTo(1);
    }
}
