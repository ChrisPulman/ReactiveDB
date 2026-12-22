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
        _ = await database.ExecuteSqlAsync("CREATE TABLE articles(id INTEGER, body VARCHAR)", token).ConfigureAwait(false);
        _ = await database.ExecuteSqlAsync("INSERT INTO articles VALUES (1, 'red fox'), (2, 'blue whale')", token).ConfigureAwait(false);
        _ = await database.ExecuteSqlAsync("PRAGMA create_fts_index('articles', 'id', 'body')", token).ConfigureAwait(false);
        const string search = "SELECT id FROM articles WHERE fts_main_articles.match_bm25(id, 'fox') IS NOT NULL";
        var rows = await database.Current.QuerySql(search, token).ToArrayAsync(token).ConfigureAwait(false);
        _ = await database.ExecuteSqlAsync("PRAGMA drop_fts_index('articles')", token).ConfigureAwait(false);
        return rows.Length == 1 && rows[0]["id"] is 1;
    }
}
