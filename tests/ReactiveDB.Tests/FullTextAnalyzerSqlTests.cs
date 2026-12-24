// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks configured full-text analyzers through SQL index creation, updates and replacement.</summary>
public sealed class FullTextAnalyzerSqlTests
{
    /// <summary>The configured analyzer creation statement.</summary>
    private const string Porter = "PRAGMA create_fts_index('docs','id','body',stemmer='PoRtEr',stopwords='the a café')";

    /// <summary>The stemmed search token.</summary>
    private const string Run = "run";

    /// <summary>The inflected search token.</summary>
    private const string Running = "running";

    /// <summary>The common stopword.</summary>
    private const string The = "the";

    /// <summary>The accent-normalized stopword.</summary>
    private const string Cafe = "cafe";

    /// <summary>Defaults retain unstemmed tokens and stopwords until explicitly configured.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DefaultsUpdatesAndOverwrite()
    {
        var db = await CreateAsync();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("PRAGMA create_fts_index('docs','id','body')", token);
        await MatchesAsync(db, Run, string.Empty);
        await MatchesAsync(db, Running, "1");
        await MatchesAsync(db, The, "1");
        _ = await db.ExecuteSqlAsync("PRAGMA drop_fts_index('docs')", token);
        _ = await db.ExecuteSqlAsync(Porter, token);
        await MatchesAsync(db, Run, "1");
        await MatchesAsync(db, The, string.Empty);
        await MatchesAsync(db, Cafe, string.Empty);
        _ = await db.ExecuteSqlAsync("UPDATE docs SET body='runs' WHERE id=3", token);
        await MatchesAsync(db, Run, "1,3");
        _ = await db.ExecuteSqlAsync("PRAGMA create_fts_index('docs','id','body',overwrite=1,stemmer='none',stopwords='none')", token);
        await MatchesAsync(db, Run, string.Empty);
        await MatchesAsync(db, Running, "1");
        await MatchesAsync(db, "runs", "3");
        await MatchesAsync(db, The, "1");
    }

    /// <summary>Stopwords pass through the same case, accent and stemming normalization as indexed and query tokens.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task StemmedAndAccentedStopwords()
    {
        var db = await CreateAsync();
        _ = await db.ExecuteSqlAsync("PRAGMA create_fts_index('docs','id','body',stemmer='porter',stopwords='RUNNING CAFÉ running')", CancellationToken.None);
        await MatchesAsync(db, Run, string.Empty);
        await MatchesAsync(db, Running, string.Empty);
        await MatchesAsync(db, Cafe, string.Empty);
        await MatchesAsync(db, "runner", "2");
    }

    /// <summary>Invalid replacement options cannot publish a snapshot or replace the existing analyzer.</summary>
    /// <param name="options">Invalid analyzer option text.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("stemmer='unknown'")]
    [Arguments("stemmer=42")]
    [Arguments("stopwords=42")]
    [Arguments("stopwords='the,a'")]
    [Arguments("stopwords='bad-word'")]
    [Arguments("stopwords='(the)'")]
    public async Task InvalidOptionsAreAtomic(string options)
    {
        var db = await CreateAsync();
        _ = await db.ExecuteSqlAsync(Porter, CancellationToken.None);
        var before = db.Current;
        var sql = $"PRAGMA create_fts_index('docs','id','body',overwrite=1,{options})";
        await Assert.That(async () => await db.ExecuteSqlAsync(sql, CancellationToken.None)).Throws<FormatException>();
        await Assert.That(db.Current).IsSameReferenceAs(before);
        await MatchesAsync(db, Run, "1");
        await MatchesAsync(db, The, string.Empty);
    }

    /// <summary>Checks matching identifiers in explicit deterministic order.</summary>
    /// <param name="db">Indexed database.</param>
    /// <param name="term">Controlled fixture search term.</param>
    /// <param name="expected">Expected comma-separated identifiers.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task MatchesAsync(Database db, string term, string expected)
    {
        var sql = $"SELECT id FROM docs WHERE fts_main_docs.match_bm25(id,'{term}') IS NOT NULL ORDER BY id";
        var rows = await db.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        var ids = new object?[rows.Length];
        for (var index = 0; index < rows.Length; index++)
        {
            ids[index] = rows[index]["id"];
        }

        await Assert.That(string.Join(',', ids)).IsEqualTo(expected);
    }

    /// <summary>Creates documents with inflected words, accents and default stopwords.</summary>
    /// <returns>The populated database.</returns>
    private static async Task<Database> CreateAsync()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE docs(id INTEGER,body VARCHAR)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO docs VALUES(1,'the CAFÉ running'),(2,'a runner'),(3,'fox')", CancellationToken.None);
        return db;
    }
}
