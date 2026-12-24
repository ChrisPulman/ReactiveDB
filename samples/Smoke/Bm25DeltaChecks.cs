// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using ReactiveDB;

namespace Smoke;

/// <summary>Checks incremental SQL search against fresh construction and a retained snapshot.</summary>
internal static class Bm25DeltaChecks
{
    /// <summary>Verifies phrase gaps and multiple document changes through public SQL.</summary>
    /// <returns>Whether incremental and rebuilt search results agree.</returns>
    internal static async Task<bool> VerifyAsync()
    {
        const string create = "CREATE TABLE articles (id VARCHAR PRIMARY KEY, body VARCHAR)";
        const string build = "PRAGMA create_fts_index('articles','id','body',stopwords='the')";
        const string phrase = "\"quick fox\"";
        var token = CancellationToken.None;
        var database = new Database();
        _ = await database.ExecuteSqlAsync(create, token);
        _ = await database.ExecuteSqlAsync("INSERT INTO articles VALUES ('a','quick the fox'),('b','quick fox'),('c','slow fox')", token);
        _ = await database.ExecuteSqlAsync(build, token);
        var original = database.Current;
        var oldPhrase = await SearchAsync(original, phrase);
        _ = await database.ExecuteSqlAsync("UPDATE articles SET body = 'quick fox' WHERE id = 'a'", token);
        _ = await database.ExecuteSqlAsync("DELETE FROM articles WHERE id = 'b'", token);
        _ = await database.ExecuteSqlAsync("INSERT INTO articles VALUES ('d','quick the fox')", token);
        var rebuilt = new Database();
        _ = await rebuilt.ExecuteSqlAsync(create, token);
        _ = await rebuilt.ExecuteSqlAsync("INSERT INTO articles VALUES ('a','quick fox'),('c','slow fox'),('d','quick the fox')", token);
        _ = await rebuilt.ExecuteSqlAsync(build, token);
        foreach (var expression in new[] { "quick", "fox", phrase, "\"quick the fox\"", "quick AND NOT slow", "slow OR quick", "NOT quick" })
        {
            if (!Equivalent(await SearchAsync(database.Current, expression), await SearchAsync(rebuilt.Current, expression)))
            {
                return false;
            }
        }

        var retained = await SearchAsync(original, phrase);
        var changed = await SearchAsync(database.Current, phrase);
        return Equivalent(oldPhrase, retained) && retained.Length == 1 && changed.Length == 1
            && Equals(retained[0]["id"], "b") && Equals(changed[0]["id"], "a");
    }

    /// <summary>Materializes ranked public SQL search results.</summary>
    /// <param name="snapshot">Pinned catalog.</param>
    /// <param name="expression">Fixed search expression without SQL quote characters.</param>
    /// <returns>Ranked identifiers and scores.</returns>
    private static async Task<IReadOnlyDictionary<string, object?>[]> SearchAsync(DatabaseSnapshot snapshot, string expression) =>
        await snapshot.QuerySql(
            $"SELECT id, fts_main_articles.match_bm25(id, '{expression}') AS score FROM articles "
            + $"WHERE fts_main_articles.match_bm25(id, '{expression}') IS NOT NULL ORDER BY score DESC, id",
            CancellationToken.None).ToArrayAsync();

    /// <summary>Checks ranked keys and finite relevance scores.</summary>
    /// <param name="actual">Incremental or retained results.</param>
    /// <param name="expected">Independent comparison results.</param>
    /// <returns>Whether every result agrees.</returns>
    private static bool Equivalent(IReadOnlyDictionary<string, object?>[] actual, IReadOnlyDictionary<string, object?>[] expected)
    {
        if (actual.Length != expected.Length)
        {
            return false;
        }

        const double tolerance = 1E-12;
        const string score = "score";
        for (var index = 0; index < actual.Length; index++)
        {
            var first = Convert.ToDouble(actual[index][score], CultureInfo.InvariantCulture);
            var second = Convert.ToDouble(expected[index][score], CultureInfo.InvariantCulture);
            if (!Equals(actual[index]["id"], expected[index]["id"]) || !double.IsFinite(first) || Math.Abs(first - second) > tolerance)
            {
                return false;
            }
        }

        return true;
    }
}
