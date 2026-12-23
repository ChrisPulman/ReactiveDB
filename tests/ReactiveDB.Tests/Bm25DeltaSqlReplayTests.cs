// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks incremental full-text state across journal and checkpoint recovery.</summary>
public sealed class Bm25DeltaSqlReplayTests
{
    /// <summary>Matching document scores in stable key order.</summary>
    private const string Search = "SELECT id, fts_main_articles.match_bm25(id,'fox') AS score FROM articles ORDER BY id";

    /// <summary>Recovers key changes, deletes and inserts, then maintains the recovered index.</summary>
    /// <param name="checkpoint">Whether to checkpoint the complex mutations before reopening.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ComplexChangesRecoverAndRemainWritable(bool checkpoint)
    {
        using var root = new TransferRoot();
        var path = root.Combine("delta-fts.dbrx");
        IReadOnlyDictionary<string, object?>[] expected;
        await using (var database = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
        {
            _ = await database.ExecuteSqlAsync("CREATE TABLE articles (id INTEGER PRIMARY KEY, body VARCHAR)", CancellationToken.None);
            _ = await database.ExecuteSqlAsync("INSERT INTO articles VALUES (1,'fox fox red'),(2,'blue whale'),(3,'fox green')", CancellationToken.None);
            _ = await database.ExecuteSqlAsync("PRAGMA create_fts_index('articles','id','body')", CancellationToken.None);
            await database.CheckpointAsync(CancellationToken.None);
            _ = await database.ExecuteSqlAsync("UPDATE articles SET id = 10, body = 'fox silver' WHERE id = 1", CancellationToken.None);
            _ = await database.ExecuteSqlAsync("DELETE FROM articles WHERE id = 3", CancellationToken.None);
            _ = await database.ExecuteSqlAsync("INSERT INTO articles VALUES (3,'fox new fox'),(4,'plain text')", CancellationToken.None);
            _ = await database.ExecuteSqlAsync("UPDATE articles SET body = 'fox blue' WHERE id = 2", CancellationToken.None);
            expected = await database.Current.QuerySql(Search, CancellationToken.None).ToArrayAsync();
            if (checkpoint)
            {
                await database.CheckpointAsync(CancellationToken.None);
            }
        }

        await using (var recovered = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
        {
            var actual = await recovered.Current.QuerySql(Search, CancellationToken.None).ToArrayAsync();
            await Assert.That(actual.Length).IsEqualTo(expected.Length);
            for (var index = 0; index < expected.Length; index++)
            {
                await Assert.That(actual[index]["id"]).IsEqualTo(expected[index]["id"]);
                await Assert.That(actual[index]["score"]).IsEqualTo(expected[index]["score"]);
            }

            _ = await recovered.ExecuteSqlAsync("UPDATE articles SET body = 'no match' WHERE id IN (2,3,10)", CancellationToken.None);
            _ = await recovered.ExecuteSqlAsync("UPDATE articles SET body = 'fox survivor' WHERE id = 4", CancellationToken.None);
        }

        await using var replayed = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
        const string matches = "SELECT id FROM articles WHERE fts_main_articles.match_bm25(id,'fox') IS NOT NULL";
        var only = await replayed.Current.QuerySql(matches, CancellationToken.None).SingleAsync();
        const int survivor = 4;
        await Assert.That(only["id"]).IsEqualTo(survivor);
    }
}
