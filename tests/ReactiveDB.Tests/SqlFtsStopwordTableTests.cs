// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks transactional capture of a stopword relation.</summary>
public sealed class SqlFtsStopwordTableTests
{
    /// <summary>Creates the destination documents.</summary>
    private const string Documents = "CREATE TABLE docs(id INTEGER,body VARCHAR)";

    /// <summary>Inserts terms matching the source after analysis.</summary>
    private const string Insert = "INSERT INTO docs VALUES (1,'running cafe'),(2,'fox')";

    /// <summary>Builds or replaces the configured index.</summary>
    private const string Build = "PRAGMA create_fts_index('docs','id','body',stemmer='porter',stopwords_table='ignored',overwrite=1)";

    /// <summary>Searches for the affected terms.</summary>
    private const string Query = "SELECT id FROM docs WHERE fts_main_docs.match_bm25(id,'run OR café') IS NOT NULL";

    /// <summary>Captures staged writes once and refreshes the list only on replacement.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task StagedCapture()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteBatchAsync($"{Documents}; {Insert}; CREATE TABLE ignored(word VARCHAR); INSERT INTO ignored VALUES ('runs'),('CAFÉ'),('runs'); {Build}", token);
        _ = await db.ExecuteSqlAsync("DELETE FROM ignored", token);
        var original = db.Current;
        await Assert.That(await original.QuerySql(Query, token).AnyAsync()).IsFalse();
        _ = await db.ExecuteSqlAsync(Build, token);
        await Assert.That((await db.Current.QuerySql(Query, token).SingleAsync())["id"]).IsEqualTo(1);
        await Assert.That(await original.QuerySql(Query, token).AnyAsync()).IsFalse();
    }

    /// <summary>Invalid stopword sources leave the previous index usable.</summary>
    /// <param name="source">Setup SQL for a malformed source.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("CREATE TABLE other(v TEXT)")]
    [Arguments("CREATE TABLE ignored(v INTEGER)")]
    [Arguments("CREATE TABLE ignored(a VARCHAR,b VARCHAR)")]
    [Arguments("CREATE TABLE ignored(v TEXT); INSERT INTO ignored VALUES (NULL)")]
    [Arguments("CREATE TABLE ignored(v TEXT); INSERT INTO ignored VALUES ('two words')")]
    public async Task InvalidReplacement(string source)
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteBatchAsync($"{Documents}; {Insert}; PRAGMA create_fts_index('docs','id','body'); {source}", token);
        await Assert.That(async () => await db.ExecuteSqlAsync(Build, token)).Throws<FormatException>();
        await Assert.That(await db.Current.QuerySql(Query, token).AnyAsync()).IsTrue();
    }

    /// <summary>Rejects options that would make the source ambiguous.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MutuallyExclusive()
    {
        const string conflicting = "PRAGMA create_fts_index('docs','id','body',stopwords='none',stopwords_table='ignored')";
        await Assert.That(static () => SqlFtsCommand.Parse(conflicting)).Throws<FormatException>();
    }

    /// <summary>Persists the terms independently of their original table.</summary>
    /// <param name="checkpoint">Whether to checkpoint before reopening.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task IndependentRecovery(bool checkpoint)
    {
        using var root = new TransferRoot();
        var path = root.Combine("stopwords.dbrx");
        var token = CancellationToken.None;
        await using (var db = await DatabaseFile.OpenAsync(path, new(), token))
        {
            _ = await db.ExecuteSqlAsync(Documents, token);
            _ = await db.ExecuteSqlAsync(Insert, token);
            _ = await db.ExecuteSqlAsync("CREATE TABLE ignored(word VARCHAR)", token);
            _ = await db.ExecuteSqlAsync("INSERT INTO ignored VALUES ('runs'),('cafe')", token);
            _ = await db.ExecuteSqlAsync(Build, token);
            _ = await db.ExecuteSqlAsync("DROP TABLE ignored", token);
            if (checkpoint)
            {
                await db.CheckpointAsync(token);
            }
        }

        await using var restored = await DatabaseFile.OpenAsync(path, new(), token);
        await Assert.That(await restored.Current.QuerySql(Query, token).AnyAsync()).IsFalse();
        const string positive = "SELECT id FROM docs WHERE fts_main_docs.match_bm25(id,'fox') IS NOT NULL";
        await Assert.That(await restored.Current.QuerySql(positive, token).AnyAsync()).IsTrue();
    }
}
