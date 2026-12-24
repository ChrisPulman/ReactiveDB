// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks selected-field full-text ranking isolation through SQL.</summary>
public sealed class SqlFtsFieldRankingTests
{
    /// <summary>Title field argument.</summary>
    private const string Title = "'title'";

    /// <summary>Body field argument.</summary>
    private const string Body = "'body'";

    /// <summary>Combined argument.</summary>
    private const string Both = "'body, title'";

    /// <summary>Expected combined matches.</summary>
    private const string AllMatches = "1,2,3";

    /// <summary>Title relevance label.</summary>
    private const string TitleScore = "title_score";

    /// <summary>Body relevance label.</summary>
    private const string BodyScore = "body_score";

    /// <summary>Creates documents with disjoint title and body matches.</summary>
    private const string Seed = "CREATE TABLE docs(id INTEGER,title VARCHAR,body VARCHAR); "
        + "INSERT INTO docs VALUES(1,'fox','bear'),(2,'bear','fox'),(3,'fox fox','fox fox'),(4,'bear',NULL)";

    /// <summary>Alternating cached statements retain their individual field selections.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CachedStatementsKeepFieldSelectionsIsolated()
    {
        var db = await CreateAsync();
        const int passes = 3;
        const int documents = 4;
        for (var iteration = 0; iteration < passes; iteration++)
        {
            await MatchesAsync(db.Current, Title, "1,3");
            await MatchesAsync(db.Current, Body, "2,3");
            await MatchesAsync(db.Current, Both, AllMatches);
            await MatchesAsync(db.Current, "NULL", AllMatches);
        }

        var rows = await db.Current.QuerySql(
            "SELECT fts_main_docs.match_bm25(id,'fox',fields:='title') AS title_score, "
            + "fts_main_docs.match_bm25(id,'fox',fields:='body') AS body_score, "
            + "fts_main_docs.match_bm25(id,'fox',fields:='body, title') AS all_score, "
            + "fts_main_docs.match_bm25(id,'fox',fields:=NULL) AS null_score, "
            + "fts_main_docs.match_bm25(id,'fox') AS default_score FROM docs ORDER BY id",
            CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(documents);
        await Assert.That(rows[0][TitleScore]).IsNotNull();
        await Assert.That(rows[0][BodyScore]).IsNull();
        await Assert.That(rows[1][TitleScore]).IsNull();
        await Assert.That(rows[1][BodyScore]).IsNotNull();
        foreach (var row in rows)
        {
            await Assert.That(row["all_score"]).IsEqualTo(row["default_score"]);
            await Assert.That(row["null_score"]).IsEqualTo(row["default_score"]);
        }
    }

    /// <summary>Wildcard index creation retains the individual text fields.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task WildcardIndexSupportsFieldIsolation()
    {
        var db = await CreateAsync(wildcard: true);
        await MatchesAsync(db.Current, Body, "2,3");
        await MatchesAsync(db.Current, Title, "1,3");
        await MatchesAsync(db.Current, Both, AllMatches);
        await MatchesAsync(db.Current, "NULL", AllMatches);
    }

    /// <summary>Retained snapshots keep selected-field scores after writes and index removal.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RetainedSnapshotKeepsFieldScoresAcrossWritesAndDrop()
    {
        var db = await CreateAsync();
        var retained = db.Current;
        const string scores = "SELECT fts_main_docs.match_bm25(id,'fox',fields:='title') AS title_score, "
            + "fts_main_docs.match_bm25(id,'fox',fields:='body') AS body_score FROM docs ORDER BY id";
        var before = await retained.QuerySql(scores, CancellationToken.None).ToArrayAsync();
        _ = await db.ExecuteBatchAsync(
            "UPDATE docs SET title='bear',body='fox' WHERE id=1; "
            + "DELETE FROM docs WHERE id=2; INSERT INTO docs VALUES(5,'fox','bear')",
            CancellationToken.None);
        await MatchesAsync(db.Current, Title, "3,5");
        await MatchesAsync(db.Current, Body, "1,3");
        await MatchesAsync(retained, Title, "1,3");
        await MatchesAsync(retained, Body, "2,3");
        _ = await db.ExecuteSqlAsync("PRAGMA drop_fts_index('docs')", CancellationToken.None);
        var after = await retained.QuerySql(scores, CancellationToken.None).ToArrayAsync();
        await Assert.That(after.Length).IsEqualTo(before.Length);
        for (var index = 0; index < before.Length; index++)
        {
            await Assert.That(after[index][TitleScore]).IsEqualTo(before[index][TitleScore]);
            await Assert.That(after[index][BodyScore]).IsEqualTo(before[index][BodyScore]);
        }
    }

    /// <summary>Selected field views keep the configured case, accent, stemmer and stopword options.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SelectedFieldsRetainAnalyzerOptions()
    {
        var db = new Database();
        _ = await db.ExecuteBatchAsync(
            "CREATE TABLE docs(id INTEGER,title VARCHAR,body VARCHAR); "
            + "INSERT INTO docs VALUES(1,'Running CAFÉ the','bear'),(2,'bear','running café the'); "
            + "PRAGMA create_fts_index('docs','id','title','body',stemmer='porter',stopwords='the',lower=0,strip_accents=0)",
            CancellationToken.None);
        await MatchesAsync(db.Current, Title, "1", "Running");
        await MatchesAsync(db.Current, Body, "2", "run");
        await MatchesAsync(db.Current, Title, string.Empty, "run");
        await MatchesAsync(db.Current, Body, "2", "café");
        await MatchesAsync(db.Current, Body, string.Empty, "cafe");
        await MatchesAsync(db.Current, Both, string.Empty, "the");
    }

    /// <summary>Non-text field selector values fail during query execution.</summary>
    /// <param name="fields">Invalid SQL field selector expression.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("42")]
    [Arguments("TRUE")]
    [Arguments("1.5")]
    public async Task NonTextFieldSelectionsAreRejected(string fields)
    {
        var db = await CreateAsync();
        var sql = $"SELECT fts_main_docs.match_bm25(id,'fox',fields:={fields}) FROM docs";
        await Assert.That(async () => await db.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        await MatchesAsync(db.Current, Title, "1,3");
    }

    /// <summary>Checkpoint recovery and journal updates preserve independently selectable fields.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FieldIsolationSurvivesCheckpointAndJournalRecovery()
    {
        using var root = new TransferRoot();
        var path = root.Combine("fts-fields.dbrx");
        var token = CancellationToken.None;
        await using (var db = await DatabaseFile.OpenAsync(path, new(), token))
        {
            _ = await db.ExecuteSqlAsync("CREATE TABLE docs(id INTEGER,title VARCHAR,body VARCHAR)", token);
            _ = await db.ExecuteSqlAsync("INSERT INTO docs VALUES(1,'fox','bear'),(2,'bear','fox'),(3,'fox fox','fox fox'),(4,'bear',NULL)", token);
            _ = await db.ExecuteSqlAsync("PRAGMA create_fts_index('docs','id','*')", token);
            await db.CheckpointAsync(token);
            _ = await db.ExecuteSqlAsync("UPDATE docs SET title='bear',body='fox' WHERE id=1", token);
        }

        await using var restored = await DatabaseFile.OpenAsync(path, new(), token);
        await MatchesAsync(restored.Current, Title, "3");
        await MatchesAsync(restored.Current, Body, AllMatches);
        await MatchesAsync(restored.Current, Both, AllMatches);
        await MatchesAsync(restored.Current, "NULL", AllMatches);
    }

    /// <summary>Creates an indexed corpus.</summary>
    /// <param name="wildcard">Whether to discover text fields with a wildcard.</param>
    /// <returns>The indexed database.</returns>
    private static async Task<Database> CreateAsync(bool wildcard = false)
    {
        var db = new Database();
        _ = await db.ExecuteBatchAsync(Seed, CancellationToken.None);
        _ = await db.ExecuteSqlAsync($"PRAGMA create_fts_index('docs','id',{(wildcard ? "'*'" : "'title','body'")})", CancellationToken.None);
        return db;
    }

    /// <summary>Checks ordered selected-field matches.</summary>
    /// <param name="snapshot">Snapshot to query.</param>
    /// <param name="fields">SQL field selector expression.</param>
    /// <param name="expected">Expected ordered identifiers.</param>
    /// <param name="term">Search text from the controlled fixture.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task MatchesAsync(DatabaseSnapshot snapshot, string fields, string expected, string term = "fox")
    {
        var sql = $"SELECT id FROM docs WHERE fts_main_docs.match_bm25(id,'{term}',fields:={fields}) IS NOT NULL ORDER BY id";
        var rows = await snapshot.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(string.Join(',', Array.ConvertAll(rows, static row => row["id"]))).IsEqualTo(expected);
    }
}
