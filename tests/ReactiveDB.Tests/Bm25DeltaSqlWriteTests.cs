// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks incremental full-text maintenance through SQL writes.</summary>
public sealed class Bm25DeltaSqlWriteTests
{
    /// <summary>Replacement document key.</summary>
    private const string Renamed = "renamed";

    /// <summary>Searches indexed documents for fox.</summary>
    private const string Fox = "SELECT doc FROM docs WHERE fts_main_docs.match_bm25(doc, 'fox') IS NOT NULL ORDER BY doc";

    /// <summary>Searches indexed documents for owl.</summary>
    private const string Owl = "SELECT doc FROM docs WHERE fts_main_docs.match_bm25(doc, 'owl') IS NOT NULL ORDER BY doc";

    /// <summary>Searches indexed documents for whale.</summary>
    private const string Whale = "SELECT doc FROM docs WHERE fts_main_docs.match_bm25(doc, 'whale') IS NOT NULL ORDER BY doc";

    /// <summary>Maintains wildcard-indexed text and document keys while retaining old snapshot results.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task WritesAndTransactionVisibility()
    {
        var database = new Database();
        var token = CancellationToken.None;
        _ = await database.ExecuteBatchAsync(
            "CREATE TABLE docs (row_id INTEGER PRIMARY KEY, doc VARCHAR, title VARCHAR, body VARCHAR, amount INTEGER); "
            + "INSERT INTO docs VALUES (1,'a','red fox',NULL,0),(2,'b',NULL,'blue whale',0),(3,'c',NULL,NULL,0)", token);
        _ = await database.ExecuteSqlAsync("PRAGMA create_fts_index('docs','doc','*')", token);
        var retained = database.Current;
        await AssertRowsAsync(retained.QuerySql(Fox, token), ["a"]);
        await AssertRowsAsync(retained.QuerySql(Whale, token), ["b"]);

        _ = await database.ExecuteSqlAsync("INSERT INTO docs VALUES (4,'d',NULL,'silver fox',0)", token);
        await AssertRowsAsync(database.Current.QuerySql(Fox, token), ["a", "d"]);
        _ = await database.ExecuteSqlAsync("UPDATE docs SET doc='renamed', title=NULL, body='owl' WHERE row_id=1", token);
        await AssertRowsAsync(database.Current.QuerySql(Fox, token), ["d"]);
        await AssertRowsAsync(database.Current.QuerySql(Owl, token), [Renamed]);
        _ = await database.ExecuteSqlAsync("UPDATE docs SET doc='e', title='fox', body=NULL WHERE row_id=2", token);
        await AssertRowsAsync(database.Current.QuerySql(Fox, token), ["d", "e"]);
        await AssertRowsAsync(database.Current.QuerySql(Whale, token), []);
        _ = await database.ExecuteBatchAsync("UPDATE docs SET title=title WHERE row_id=3; UPDATE docs SET amount=amount WHERE row_id=3", token);
        await AssertRowsAsync(database.Current.QuerySql(Fox, token), ["d", "e"]);
        _ = await database.ExecuteSqlAsync("DELETE FROM docs WHERE row_id=4", token);
        await AssertRowsAsync(database.Current.QuerySql(Fox, token), ["e"]);

        _ = await database.WriteAsync(
            async (transaction, cancellationToken) =>
            {
                _ = await transaction.ExecuteSqlAsync("UPDATE docs SET body='fox' WHERE row_id=3", cancellationToken);
                _ = await transaction.ExecuteSqlAsync("INSERT INTO docs VALUES (5,'f','fox',NULL,0)", cancellationToken);
                _ = await transaction.ExecuteSqlAsync("DELETE FROM docs WHERE row_id=2", cancellationToken);
                await AssertRowsAsync(transaction.QuerySql(Fox, cancellationToken), ["c", "f"]);
                await AssertRowsAsync(database.Current.QuerySql(Fox, cancellationToken), ["e"]);
            }, token);
        await AssertRowsAsync(database.Current.QuerySql(Fox, token), ["c", "f"]);
        await AssertRowsAsync(database.Current.QuerySql(Owl, token), [Renamed]);

        await Assert.That(async () => await database.WriteAsync(
            static async (transaction, cancellationToken) =>
            {
                _ = await transaction.ExecuteSqlAsync("DELETE FROM docs WHERE row_id=3", cancellationToken);
                _ = await transaction.ExecuteSqlAsync("UPDATE docs SET body='fox' WHERE row_id=1", cancellationToken);
                await AssertRowsAsync(transaction.QuerySql(Fox, cancellationToken), ["f", Renamed]);
                throw new InvalidOperationException("rollback");
            }, token)).Throws<InvalidOperationException>();
        await AssertRowsAsync(database.Current.QuerySql(Fox, token), ["c", "f"]);
        await AssertRowsAsync(database.Current.QuerySql(Owl, token), [Renamed]);
        await AssertRowsAsync(retained.QuerySql(Fox, token), ["a"]);
        await AssertRowsAsync(retained.QuerySql(Whale, token), ["b"]);
    }

    /// <summary>Checks matching document keys in SQL order.</summary>
    /// <param name="source">Query result stream.</param>
    /// <param name="expected">Expected document keys.</param>
    /// <returns>Test completion.</returns>
    private static async Task AssertRowsAsync(IAsyncEnumerable<IReadOnlyDictionary<string, object?>> source, string[] expected)
    {
        var rows = await source.ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(expected.Length);
        for (var index = 0; index < expected.Length; index++)
        {
            await Assert.That(rows[index]["doc"]).IsEqualTo(expected[index]);
        }
    }
}
