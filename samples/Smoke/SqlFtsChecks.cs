// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB;

namespace Smoke;

/// <summary>Checks the SQL full-text index lifecycle in the package consumer.</summary>
internal static class SqlFtsChecks
{
    /// <summary>Creates an index, searches it and removes it.</summary>
    /// <returns>Whether the search found the expected article.</returns>
    internal static async Task<bool> VerifyAsync()
    {
        var database = new Database();
        var token = CancellationToken.None;
        _ = await database.ExecuteSqlAsync("CREATE TABLE articles(id INTEGER, body VARCHAR, title VARCHAR)", token).ConfigureAwait(false);
        _ = await database.ExecuteSqlAsync("INSERT INTO articles VALUES (1, 'red fox', 'animal'), (2, 'blue whale', 'fox')", token).ConfigureAwait(false);
        _ = await database.ExecuteSqlAsync("PRAGMA create_fts_index('articles', 'id', 'body', 'title')", token).ConfigureAwait(false);
        const string search = "SELECT id FROM articles WHERE fts_main_articles.match_bm25(id, 'fox owl', fields:='body', k:=1.5, b:=0, conjunctive:=false) IS NOT NULL";
        var rows = await database.Current.QuerySql(search, token).ToArrayAsync(token).ConfigureAwait(false);
        _ = await database.ExecuteSqlAsync("PRAGMA drop_fts_index('articles')", token).ConfigureAwait(false);
        if (rows.Length != 1 || rows[0]["id"] is not 1)
        {
            return false;
        }

        return await VerifyAnalyzerAsync(database, token).ConfigureAwait(false);
    }

    /// <summary>Checks explicit Porter stemming and normalized stopwords through SQL matching.</summary>
    /// <param name="database">Smoke database with the original lifecycle check completed.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>Whether inflected words match and excluded tokens produce no hits.</returns>
    private static async Task<bool> VerifyAnalyzerAsync(Database database, CancellationToken token)
    {
        _ = await database.ExecuteSqlAsync("CREATE TABLE analyzed(id INTEGER, body VARCHAR)", token).ConfigureAwait(false);
        _ = await database.ExecuteSqlAsync("INSERT INTO analyzed VALUES (1, 'The running café'), (2, 'blue whale')", token).ConfigureAwait(false);
        _ = await database.ExecuteSqlAsync(
            "PRAGMA create_fts_index('analyzed','id','body',stemmer='porter',stopwords='the café')",
            token).ConfigureAwait(false);
        const string stemSearch = "SELECT id FROM analyzed WHERE fts_main_analyzed.match_bm25(id,'run') IS NOT NULL";
        var matches = await database.Current.QuerySql(stemSearch, token).ToArrayAsync(token).ConfigureAwait(false);
        const string stopSearch = "SELECT id FROM analyzed WHERE fts_main_analyzed.match_bm25(id,'the OR cafe') IS NOT NULL";
        var excluded = await database.Current.QuerySql(stopSearch, token).ToArrayAsync(token).ConfigureAwait(false);
        _ = await database.ExecuteSqlAsync("PRAGMA drop_fts_index('analyzed')", token).ConfigureAwait(false);
        return matches.Length == 1 && matches[0]["id"] is 1 && excluded.Length == 0;
    }
}
