// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks that stored tables, indexes and changed rows follow the collation of a comparison.</summary>
public sealed class CollatedStorageTests
{
    /// <summary>An index built without a collation gives no answer to a collated comparison.</summary>
    /// <param name="index">Index over the text column.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("CREATE INDEX i ON words (v)")]
    [Arguments("CREATE UNIQUE INDEX i ON words (v)")]
    [Arguments("CREATE INDEX i ON words (v COLLATE nocase)")]
    [Arguments("CREATE INDEX i ON words (v COLLATE noaccent)")]
    public async Task IndexesFollowCollation(string index)
    {
        var database = await CreateAsync(index);
        await CollationAssertions.CheckAsync(database, "SELECT id FROM words WHERE v COLLATE nocase = 'A' ORDER BY id", "1; 2");
        await CollationAssertions.CheckAsync(database, "SELECT id FROM words WHERE v = 'A' COLLATE nocase ORDER BY id", "1; 2");
        await CollationAssertions.CheckAsync(database, "SELECT id FROM words WHERE v = 'A' ORDER BY id", "2");
        await CollationAssertions.CheckAsync(database, "SELECT id FROM words WHERE v COLLATE nocase IN ('A', 'x') ORDER BY id", "1; 2");
        await CollationAssertions.CheckAsync(database, "SELECT id FROM words WHERE v COLLATE nocase IN (SELECT 'A') ORDER BY id", "1; 2");
        await CollationAssertions.CheckAsync(database, "SELECT id FROM words WHERE v COLLATE nocase BETWEEN 'A' AND 'a' ORDER BY id", "1; 2");
        await CollationAssertions.CheckAsync(database, "SELECT id FROM words WHERE v COLLATE nocase LIKE 'A%' ORDER BY id", "1; 2");
        await CollationAssertions.CheckAsync(database, "SELECT id FROM words WHERE v COLLATE nocase >= 'B' ORDER BY id", "3");
        await CollationAssertions.CheckAsync(database, "SELECT min(v COLLATE nocase), max(v COLLATE nocase), min(v), max(v) FROM words", "a, B, A, a");
        await CollationAssertions.CheckAsync(database, "SELECT l.id, r.id FROM words l JOIN words r ON l.v COLLATE nocase = r.v AND l.id < r.id", "1, 2");
        await CollationAssertions.CheckAsync(database, "SELECT v FROM words ORDER BY v COLLATE nocase, id LIMIT 2", "a; A");
    }

    /// <summary>Updates, deletes and checks compare with the collation.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ChangesFollowCollation()
    {
        var database = await CreateAsync("CREATE INDEX i ON words (v)");
        await database.ExecuteSqlAsync("UPDATE words SET v = 'z' WHERE v COLLATE nocase IN (SELECT 'b')", CancellationToken.None);
        await database.ExecuteSqlAsync("DELETE FROM words WHERE nullif(v COLLATE nocase, 'A') IS NULL", CancellationToken.None);
        await CollationAssertions.CheckAsync(database, "SELECT id, v FROM words", "3, z");
        await database.ExecuteSqlAsync("CREATE TABLE checked(v VARCHAR CHECK (CASE v COLLATE nocase WHEN 'a' THEN true ELSE false END))", CancellationToken.None);
        await database.ExecuteSqlAsync("INSERT INTO checked VALUES ('A')", CancellationToken.None);
        await Assert.That(async () => await database.ExecuteSqlAsync("INSERT INTO checked VALUES ('b')", CancellationToken.None)).Throws<InvalidOperationException>();
    }

    /// <summary>Column and unique index definitions reject a collation they cannot enforce.</summary>
    /// <param name="sql">Rejected definition.</param>
    /// <param name="message">Exact diagnostic.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("CREATE TABLE t(v VARCHAR COLLATE nocase)", "Unsupported or repeated constraint on 'v'.")]
    [Arguments("CREATE UNIQUE INDEX u ON words (v COLLATE nocase)", "UNIQUE cannot be combined with an index method or a collation.")]
    public async Task DefinitionsRejectCollation(string sql, string message)
    {
        var database = await CreateAsync("CREATE INDEX i ON words (v)");
        var error = await Assert.That(async () => await database.ExecuteSqlAsync(sql, CancellationToken.None)).Throws<FormatException>();
        await Assert.That(error!.Message).IsEqualTo(message);
    }

    /// <summary>Creates a table with two spellings of one word.</summary>
    /// <param name="index">Index definition.</param>
    /// <returns>Filled database.</returns>
    private static async Task<Database> CreateAsync(string index)
    {
        var database = new Database();
        foreach (var sql in new[] { "CREATE TABLE words(id INTEGER PRIMARY KEY, v VARCHAR)", index, "INSERT INTO words VALUES (1, 'a'), (2, 'A'), (3, 'B')" })
        {
            await database.ExecuteSqlAsync(sql, CancellationToken.None);
        }

        return database;
    }
}
