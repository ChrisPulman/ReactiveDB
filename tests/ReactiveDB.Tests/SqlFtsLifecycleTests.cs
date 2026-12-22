// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks the SQL full-text index lifecycle.</summary>
public sealed class SqlFtsLifecycleTests
{
    /// <summary>Identifier of the original fox document.</summary>
    private const int FirstId = 1;

    /// <summary>Identifier of the original whale document.</summary>
    private const int SecondId = 2;

    /// <summary>Identifier of the subsequently inserted document.</summary>
    private const int ThirdId = 3;

    /// <summary>Finds indexed fox documents in identifier order.</summary>
    private const string Search = "SELECT id FROM articles WHERE fts_main_articles.match_bm25(id, 'fox') IS NOT NULL ORDER BY id";

    /// <summary>Creates an index, maintains it after writes, rebuilds it, and drops it through SQL.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task IndexLifecycle_MaintainsCurrentMatchesAndRemovesIndex()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE articles(id INTEGER, body VARCHAR)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("INSERT INTO articles VALUES (1, 'red fox'), (2, 'blue whale')", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("PRAGMA create_fts_index('articles', 'id', 'body')", CancellationToken.None);
        await AssertMatchesAsync(database, [FirstId]);

        _ = await database.ExecuteSqlAsync("UPDATE articles SET body = 'green hare' WHERE id = 1", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("PRAGMA create_fts_index('articles', 'id', 'body', overwrite=1)", CancellationToken.None);
        await AssertMatchesAsync(database, []);
        _ = await database.ExecuteSqlAsync("UPDATE articles SET body = 'blue fox' WHERE id = 2", CancellationToken.None);
        await AssertMatchesAsync(database, [SecondId]);
        _ = await database.ExecuteSqlAsync("INSERT INTO articles VALUES (3, 'silver fox')", CancellationToken.None);
        await AssertMatchesAsync(database, [SecondId, ThirdId]);

        _ = await database.ExecuteSqlAsync("PRAGMA create_fts_index('articles', 'id', 'body', overwrite=1)", CancellationToken.None);
        await AssertMatchesAsync(database, [SecondId, ThirdId]);
        _ = await database.ExecuteSqlAsync("PRAGMA drop_fts_index('articles')", CancellationToken.None);
        await Assert.That(async () => await database.Current.QuerySql(Search, CancellationToken.None).ToArrayAsync()).Throws<InvalidOperationException>();
        _ = await database.ExecuteSqlAsync("PRAGMA create_fts_index('articles', 'id', 'body')", CancellationToken.None);
        await AssertMatchesAsync(database, [SecondId, ThirdId]);
    }

    /// <summary>Checks matching document identifiers against the current database snapshot.</summary>
    /// <param name="database">Database containing the index.</param>
    /// <param name="expected">Expected identifiers in query order.</param>
    /// <returns>A task representing the asynchronous assertion.</returns>
    private static async Task AssertMatchesAsync(Database database, int[] expected)
    {
        var rows = await database.Current.QuerySql(Search, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(expected.Length);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index]["id"]).IsEqualTo(expected[index]);
        }
    }
}
