// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks transactional SQL full-text index lifecycle operations.</summary>
public sealed class SqlFtsTransactionTests
{
    /// <summary>The public index creation statement.</summary>
    private const string Create = "PRAGMA create_fts_index('articles','id','body')";

    /// <summary>The public index removal statement.</summary>
    private const string Drop = "PRAGMA drop_fts_index('articles')";

    /// <summary>Initial committed table and rows.</summary>
    private const string Setup = "CREATE TABLE articles (id INTEGER, body VARCHAR); INSERT INTO articles VALUES (1,'red fox'),(2,'blue whale')";

    /// <summary>The number of committed source articles.</summary>
    private const int ArticleCount = 2;

    /// <summary>Rolling back creation removes the index and allows subsequent creation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RollbackCreation()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteBatchAsync(Setup, token);
        await Assert.That(async () => await db.ExecuteReturningAsync(Create, token)).Throws<FormatException>();
        _ = await db.ExecuteBatchAsync($"BEGIN; {Create}; ROLLBACK", token);
        await Assert.That(async () => await db.ExecuteSqlAsync(Drop, token)).Throws<KeyNotFoundException>();
        _ = await db.ExecuteSqlAsync(Create, token);
        _ = await db.ExecuteSqlAsync(Drop, token);
    }

    /// <summary>Duplicate creation fails, explicit overwrite succeeds, and a rolled-back drop retains the index.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DuplicateOverwriteAndDropRollback()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteBatchAsync(Setup, token);
        _ = await db.ExecuteSqlAsync(Create, token);
        var committed = db.Current;
        await Assert.That(async () => await db.ExecuteSqlAsync(Create, token)).Throws<InvalidOperationException>();
        await Assert.That(db.Current).IsSameReferenceAs(committed);
        _ = await db.ExecuteSqlAsync("PRAGMA create_fts_index('articles','id','body',overwrite=1)", token);
        _ = await db.ExecuteBatchAsync($"BEGIN; {Drop}; ROLLBACK", token);
        await Assert.That(async () => await db.ExecuteSqlAsync(Create, token)).Throws<InvalidOperationException>();
        _ = await db.ExecuteSqlAsync(Drop, token);
        await Assert.That(async () => await db.ExecuteSqlAsync(Drop, token)).Throws<KeyNotFoundException>();
    }

    /// <summary>Missing source tables fail without publishing a new snapshot.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MissingTableDoesNotPublish()
    {
        var db = new Database();
        var committed = db.Current;
        await Assert.That(async () => await db.ExecuteSqlAsync(Create, CancellationToken.None)).Throws<FormatException>();
        await Assert.That(db.Current).IsSameReferenceAs(committed);
    }

    /// <summary>A failed transaction batch preserves previously committed articles and their index.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FailedBatchRetainsCommittedState()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteBatchAsync(Setup, token);
        _ = await db.ExecuteSqlAsync(Create, token);
        var committed = db.Current;
        await Assert.That(async () => await db.ExecuteBatchAsync($"BEGIN; {Drop}; INSERT INTO articles VALUES (3,'green fox'); PRAGMA create_fts_index('missing','id','body'); COMMIT", token))
            .Throws<FormatException>();
        await Assert.That(db.Current).IsSameReferenceAs(committed);
        var rows = await db.Current.QuerySql("SELECT id, body FROM articles ORDER BY id", token).ToArrayAsync(token);
        await Assert.That(rows.Length).IsEqualTo(ArticleCount);
        await Assert.That(rows[0]["body"]).IsEqualTo("red fox");
        await Assert.That(rows[1]["body"]).IsEqualTo("blue whale");
        await Assert.That(async () => await db.ExecuteSqlAsync(Create, token)).Throws<InvalidOperationException>();
        _ = await db.ExecuteSqlAsync(Drop, token);
    }
}
