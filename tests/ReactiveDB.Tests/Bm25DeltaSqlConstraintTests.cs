// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks rejected incremental full-text key changes do not publish rows or index deltas.</summary>
public sealed class Bm25DeltaSqlConstraintTests
{
    /// <summary>Original indexed document query.</summary>
    private const string Fox = "SELECT rowid FROM docs WHERE fts_main_docs.match_bm25(docid,'fox') IS NOT NULL";

    /// <summary>Query for successfully updated indexed content.</summary>
    private const string Wolf = "SELECT rowid FROM docs WHERE fts_main_docs.match_bm25(docid,'wolf') IS NOT NULL";

    /// <summary>Invalid key edits leave the database unchanged and later valid updates recover durably.</summary>
    /// <param name="invalid">Mutation violating the indexed document key contract.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("INSERT INTO docs VALUES(3,NULL,'fox')")]
    [Arguments("UPDATE docs SET docid=NULL WHERE rowid=1")]
    [Arguments("UPDATE docs SET docid=20 WHERE rowid=1")]
    public async Task RejectedKeyChangesDoNotPublishAndRecover(string invalid)
    {
        using var root = new TransferRoot();
        var path = root.Combine("constraints.dbrx");
        var token = CancellationToken.None;
        await using (var database = await DatabaseFile.OpenAsync(path, new(), token))
        {
            _ = await database.ExecuteSqlAsync("CREATE TABLE docs(rowid INTEGER PRIMARY KEY, docid INTEGER, body VARCHAR)", token);
            _ = await database.ExecuteSqlAsync("INSERT INTO docs VALUES(1,10,'fox'),(2,20,'whale')", token);
            _ = await database.ExecuteSqlAsync("PRAGMA create_fts_index('docs','docid','body')", token);
            await database.CheckpointAsync(token);
            var original = database.Current;
            await Assert.That(async () => await database.ExecuteSqlAsync(invalid, token)).Throws<FormatException>();
            await Assert.That(database.Current).IsSameReferenceAs(original);
            var fox = await database.Current.QuerySql(Fox, token).SingleAsync();
            await Assert.That(fox["rowid"]).IsEqualTo(1);
            var rows = await database.Current.QuerySql("SELECT docid FROM docs ORDER BY rowid", token).ToArrayAsync();
            const int expectedRows = 2;
            const int firstKey = 10;
            const int secondKey = 20;
            await Assert.That(rows.Length).IsEqualTo(expectedRows);
            await Assert.That(rows[0]["docid"]).IsEqualTo(firstKey);
            await Assert.That(rows[1]["docid"]).IsEqualTo(secondKey);
            _ = await database.ExecuteSqlAsync("UPDATE docs SET body='wolf' WHERE rowid=1", token);
            await VerifyWolfAsync(database);
        }

        await using (var replayed = await DatabaseFile.OpenAsync(path, new(), token))
        {
            await VerifyWolfAsync(replayed);
            await replayed.CheckpointAsync(token);
        }

        await using var restored = await DatabaseFile.OpenAsync(path, new(), token);
        await VerifyWolfAsync(restored);
    }

    /// <summary>Checks the accepted delta replaced old postings and retained the document identity.</summary>
    /// <param name="database">Current or recovered database.</param>
    /// <returns>Verification completion.</returns>
    private static async Task VerifyWolfAsync(DatabaseFile database)
    {
        var fox = await database.Current.QuerySql(Fox, CancellationToken.None).ToArrayAsync();
        await Assert.That(fox.Length).IsEqualTo(0);
        var wolf = await database.Current.QuerySql(Wolf, CancellationToken.None).SingleAsync();
        await Assert.That(wolf["rowid"]).IsEqualTo(1);
    }
}
