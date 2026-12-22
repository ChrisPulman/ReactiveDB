// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks index-scoped full text matching from SQL expressions.</summary>
public sealed class SqlFtsMatchTests
{
    /// <summary>Score result column.</summary>
    private const string Score = "score";

    /// <summary>Rows in the indexed article corpus.</summary>
    private const int ArticleCount = 4;

    /// <summary>Unindexed identifier.</summary>
    private const int MissingId = 99;

    /// <summary>Checks positive relevance, term frequency ranking and unmatched null scores.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ScoresRankMatchingArticles()
    {
        var db = await CreateAsync();
        var rows = await db.Current.QuerySql("SELECT fts_main_articles.match_bm25(id, 'fox') AS score FROM articles ORDER BY id", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(ArticleCount);
        var first = Convert.ToDouble(rows[0][Score]);
        var second = Convert.ToDouble(rows[1][Score]);
        await Assert.That(first > 0).IsTrue();
        await Assert.That(second > first).IsTrue();
        await Assert.That(rows[2][Score]).IsNull();
        await Assert.That(rows[3][Score]).IsNull();
    }

    /// <summary>Checks null keys, null query text and keys absent from the snapshot.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NullAndMissingInputsHaveNoScore()
    {
        var db = await CreateAsync();
        var sql = $"SELECT fts_main_articles.match_bm25(NULL, 'fox') AS null_key, fts_main_articles.match_bm25({MissingId}, 'fox') AS missing_key, fts_main_articles.match_bm25(1, NULL) AS null_query";
        var row = await db.Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["null_key"]).IsNull();
        await Assert.That(row["missing_key"]).IsNull();
        await Assert.That(row["null_query"]).IsNull();
    }

    /// <summary>Checks phrase adjacency and Boolean membership through SQL.</summary>
    /// <param name="query">Full text query.</param>
    /// <param name="expected">Matching identifiers.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("\"red fox\"", "1")]
    [Arguments("fox AND red", "1,2")]
    [Arguments("fox AND NOT red", "")]
    [Arguments("fox OR whale", "1,2,3")]
    public async Task PhraseAndBooleanQueries(string query, string expected)
    {
        var db = await CreateAsync();
        var sql = $"SELECT id FROM articles WHERE fts_main_articles.match_bm25(id, '{query}') IS NOT NULL ORDER BY id";
        var rows = await db.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(string.Join(',', Array.ConvertAll(rows, static row => row["id"]))).IsEqualTo(expected);
    }

    /// <summary>Evaluates query text independently for each input row.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DynamicQueryTextUsesCurrentRow()
    {
        var db = await CreateAsync();
        var rows = await db.Current.QuerySql(
            "SELECT id, fts_main_articles.match_bm25(id, CASE WHEN id = 3 THEN 'whale' ELSE 'fox' END) AS score FROM articles ORDER BY id",
            CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(ArticleCount);
        await Assert.That(rows[0][Score]).IsNotNull();
        await Assert.That(rows[1][Score]).IsNotNull();
        await Assert.That(rows[2][Score]).IsNotNull();
        await Assert.That(rows[3][Score]).IsNull();
    }

    /// <summary>Reports invalid full text grammar during SQL execution.</summary>
    /// <param name="query">Malformed search text.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("fox AND")]
    [Arguments("(fox")]
    [Arguments("\"fox")]
    public async Task InvalidQueriesAreRejected(string query)
    {
        var db = await CreateAsync();
        var sql = $"SELECT fts_main_articles.match_bm25(id, '{query}') AS score FROM articles ORDER BY id";
        await Assert.That(async () => await db.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }

    /// <summary>Creates and indexes an article corpus with repeated and nonadjacent terms.</summary>
    /// <returns>Indexed database.</returns>
    private static async Task<Database> CreateAsync()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE articles (id INTEGER, body VARCHAR)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO articles VALUES (1, 'red fox'), (2, 'fox fox red'), (3, 'blue whale'), (4, NULL)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("PRAGMA create_fts_index('articles','id','body')", CancellationToken.None);
        return db;
    }
}
