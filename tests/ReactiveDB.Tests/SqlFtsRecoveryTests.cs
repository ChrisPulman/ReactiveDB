// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks SQL full-text index recovery alongside ordinary indexes.</summary>
public sealed class SqlFtsRecoveryTests
{
    /// <summary>Identifier of the inserted matching document.</summary>
    private const int NewDocument = 3;

    /// <summary>Creates the full-text index over article bodies.</summary>
    private const string CreateFts = "PRAGMA create_fts_index('articles', 'id', '*')";

    /// <summary>Finds matching article identifiers in deterministic order.</summary>
    private const string Matches = "SELECT id FROM articles WHERE fts_main_articles.match_bm25(id, 'fox') IS NOT NULL ORDER BY id";

    /// <summary>Recovers creation, checkpoint, subsequent mutations and removal of the FTS index.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RecoversIndexAndJournalChanges()
    {
        using var root = new TransferRoot();
        var path = root.Combine("fts-recovery.dbrx");
        var token = CancellationToken.None;
        await using (var database = await DatabaseFile.OpenAsync(path, new(), token))
        {
            _ = await database.ExecuteSqlAsync("CREATE TABLE articles (id INTEGER PRIMARY KEY, code INTEGER, body VARCHAR)", token);
            _ = await database.ExecuteSqlAsync("INSERT INTO articles VALUES (1, 10, 'quick fox'), (2, 20, 'brown bear')", token);
            _ = await database.ExecuteSqlAsync("CREATE UNIQUE INDEX article_code ON articles (code)", token);
            _ = await database.ExecuteSqlAsync(CreateFts, token);
            await AssertMatchesAsync(database, [1]);
        }

        await using (var replayed = await DatabaseFile.OpenAsync(path, new(), token))
        {
            await AssertMatchesAsync(replayed, [1]);
            await AssertUniqueIndexAsync(replayed);
            await replayed.CheckpointAsync(token);
        }

        await using (var checkpointed = await DatabaseFile.OpenAsync(path, new(), token))
        {
            await AssertMatchesAsync(checkpointed, [1]);
            _ = await checkpointed.ExecuteSqlAsync("DELETE FROM articles WHERE id = 1", token);
            _ = await checkpointed.ExecuteSqlAsync("INSERT INTO articles VALUES (3, 30, 'red fox')", token);
            await AssertMatchesAsync(checkpointed, [NewDocument]);
        }

        await using (var replayed = await DatabaseFile.OpenAsync(path, new(), token))
        {
            await AssertMatchesAsync(replayed, [NewDocument]);
            await AssertUniqueIndexAsync(replayed);
            _ = await replayed.ExecuteSqlAsync("PRAGMA drop_fts_index('articles')", token);
        }

        await using (var dropped = await DatabaseFile.OpenAsync(path, new(), token))
        {
            await AssertUniqueIndexAsync(dropped);
            _ = await dropped.ExecuteSqlAsync(CreateFts, token);
            await AssertMatchesAsync(dropped, [NewDocument]);
            await dropped.CheckpointAsync(token);
        }

        await using var restored = await DatabaseFile.OpenAsync(path, new(), token);
        await AssertMatchesAsync(restored, [NewDocument]);
        await AssertUniqueIndexAsync(restored);
    }

    /// <summary>Checks that both analyzer switches survive checkpoint recovery.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RestoresAnalyzerOptions()
    {
        using var root = new TransferRoot();
        var path = root.Combine("fts-options.dbrx");
        var token = CancellationToken.None;
        await using (var database = await DatabaseFile.OpenAsync(path, new(), token))
        {
            _ = await database.ExecuteSqlAsync("CREATE TABLE articles(id INTEGER, body VARCHAR, title VARCHAR)", token);
            _ = await database.ExecuteSqlAsync("INSERT INTO articles VALUES (1, 'Fox', 'café'), (2, 'fox', 'cafe')", token);
            _ = await database.ExecuteSqlAsync("PRAGMA create_fts_index('articles','id','body','title',lower=0,strip_accents=0)", token);
            await database.CheckpointAsync(token);
        }

        await using var restored = await DatabaseFile.OpenAsync(path, new(), token);
        const int lowerCase = 2;
        await AssertMatchesAsync(restored, [lowerCase]);
        const string query = "SELECT id FROM articles WHERE fts_main_articles.match_bm25(id, 'café') IS NOT NULL";
        var row = await restored.Current.QuerySql(query, token).SingleAsync();
        await Assert.That(row["id"]).IsEqualTo(1);
    }

    /// <summary>Checks the matching identifiers against the expected set.</summary>
    /// <param name="database">Database file.</param>
    /// <param name="expected">Ordered identifiers.</param>
    /// <returns>Test completion.</returns>
    private static async Task AssertMatchesAsync(DatabaseFile database, int[] expected)
    {
        var rows = await database.Current.QuerySql(Matches, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(expected.Length);
        for (var index = 0; index < expected.Length; index++)
        {
            await Assert.That(rows[index]["id"]).IsEqualTo(expected[index]);
        }
    }

    /// <summary>Checks that the ordinary unique index is still enforced.</summary>
    /// <param name="database">Database file.</param>
    /// <returns>Test completion.</returns>
    private static async Task AssertUniqueIndexAsync(DatabaseFile database) =>
        await Assert.That(async () => await database.ExecuteSqlAsync("INSERT INTO articles VALUES (99, 20, 'duplicate')", CancellationToken.None)).Throws<InvalidOperationException>();
}
