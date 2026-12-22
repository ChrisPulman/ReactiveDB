// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks full text index isolation through public SQL snapshots.</summary>
public sealed class SqlFtsSnapshotTests
{
    /// <summary>Score result column.</summary>
    private const string Score = "score";

    /// <summary>Score query shared by retained and current snapshots.</summary>
    private const string Scores = "SELECT id, fts_main_articles.match_bm25(id, 'apple') AS score FROM articles ORDER BY id";

    /// <summary>Number of indexed articles.</summary>
    private const int ArticleCount = 2;

    /// <summary>The first article identifier.</summary>
    private const int FirstArticle = 1;

    /// <summary>Retained snapshots keep their rows and index after later updates and index removal.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task RetainedSnapshotKeepsScoresAcrossUpdateAndDrop()
    {
        var database = new Database();
        _ = await database.ExecuteBatchAsync("CREATE TABLE articles (id INTEGER, body VARCHAR); INSERT INTO articles VALUES (1, 'apple apple'), (2, 'pear')", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("PRAGMA create_fts_index('articles', 'id', 'body')", CancellationToken.None);
        var retained = database.Current;
        var before = await retained.QuerySql(Scores, CancellationToken.None).ToArrayAsync();
        await Assert.That(before.Length).IsEqualTo(ArticleCount);
        await Assert.That(before[0]["id"]).IsEqualTo(FirstArticle);
        await Assert.That(before[0][Score]).IsNotNull();
        await Assert.That(before[1][Score]).IsNull();

        _ = await database.ExecuteBatchAsync("UPDATE articles SET body = 'pear' WHERE id = 1; UPDATE articles SET body = 'apple apple' WHERE id = 2", CancellationToken.None);
        var current = await database.Current.QuerySql(Scores, CancellationToken.None).ToArrayAsync();
        await Assert.That(current.Length).IsEqualTo(ArticleCount);
        await Assert.That(current[0][Score]).IsNull();
        await Assert.That(current[1][Score]).IsNotNull();
        var afterUpdate = await retained.QuerySql(Scores, CancellationToken.None).ToArrayAsync();
        for (var index = 0; index < ArticleCount; index++)
        {
            await Assert.That(afterUpdate[index][Score]).IsEqualTo(before[index][Score]);
        }

        _ = await database.ExecuteSqlAsync("PRAGMA drop_fts_index('articles')", CancellationToken.None);
        var afterDrop = await retained.QuerySql(Scores, CancellationToken.None).ToArrayAsync();
        await Assert.That(afterDrop.Length).IsEqualTo(ArticleCount);
        for (var index = 0; index < ArticleCount; index++)
        {
            await Assert.That(afterDrop[index][Score]).IsEqualTo(before[index][Score]);
        }

        var bodies = await retained.QuerySql("SELECT body FROM articles ORDER BY id", CancellationToken.None).ToArrayAsync();
        await Assert.That(bodies[0]["body"]).IsEqualTo("apple apple");
        await Assert.That(bodies[1]["body"]).IsEqualTo("pear");
    }
}
