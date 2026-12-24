// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks incremental SQL BM25 scores match a fresh index after corpus and phrase changes.</summary>
public sealed class Bm25DeltaSqlScoresTests
{
    /// <summary>The score projection includes inactive documents as null scores.</summary>
    private const string Scores = "SELECT id, fts_main_docs.match_bm25(id,'fox') AS term, "
        + "fts_main_docs.match_bm25(id,'\"red fox\"') AS phrase FROM docs ORDER BY id";

    /// <summary>The explicit full rebuild used as a differential reference.</summary>
    private const string Rebuild = "PRAGMA create_fts_index('docs','id','body',overwrite=1)";

    /// <summary>The single-term score alias.</summary>
    private const string Term = "term";

    /// <summary>The phrase score alias.</summary>
    private const string Phrase = "phrase";

    /// <summary>Changes phrase frequency, document length, document frequency, corpus size and document identity.</summary>
    private static readonly string[] Changes =
    [
        "UPDATE docs SET body='red fox' WHERE id=1",
        "UPDATE docs SET body='red fox red fox red fox' WHERE id=3",
        "INSERT INTO docs VALUES(5,'whale whale whale whale whale whale whale whale')",
        "DELETE FROM docs WHERE id=2",
        "UPDATE docs SET id=9,body='red fox' WHERE id=5",
        "UPDATE docs SET body=NULL WHERE id=3",
    ];

    /// <summary>Every incremental modification preserves actual term and repeated-phrase scores against full rebuilding.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task IncrementalScoresEqualFreshRebuild()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE docs(id INTEGER,body VARCHAR)", token);
        _ = await db.ExecuteSqlAsync("INSERT INTO docs VALUES(1,'red fox red fox'),(2,'red fox'),(3,'blue whale'),(4,'')", token);
        _ = await db.ExecuteSqlAsync("PRAGMA create_fts_index('docs','id','body')", token);
        await CompareRebuildAsync(db);
        foreach (var mutation in Changes)
        {
            _ = await db.ExecuteSqlAsync(mutation, token);
            await CompareRebuildAsync(db);
        }
    }

    /// <summary>Compares every actual score and null against the same rows after rebuilding the index.</summary>
    /// <param name="db">Indexed corpus database.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task CompareRebuildAsync(Database db)
    {
        var token = CancellationToken.None;
        var incremental = await db.Current.QuerySql(Scores, token).ToArrayAsync(token);
        await Assert.That(incremental[0][Term]).IsTypeOf<double>();
        await Assert.That(incremental[0][Phrase]).IsTypeOf<double>();
        _ = await db.ExecuteSqlAsync(Rebuild, token);
        var rebuilt = await db.Current.QuerySql(Scores, token).ToArrayAsync(token);
        await Assert.That(rebuilt.Length).IsEqualTo(incremental.Length);
        for (var index = 0; index < incremental.Length; index++)
        {
            await Assert.That(rebuilt[index]["id"]).IsEqualTo(incremental[index]["id"]);
            await Assert.That(rebuilt[index][Term]).IsEqualTo(incremental[index][Term]);
            await Assert.That(rebuilt[index][Phrase]).IsEqualTo(incremental[index][Phrase]);
        }
    }
}
