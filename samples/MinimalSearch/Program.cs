// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using ReactiveDB;

// This application uses the spatial extension and full-text search. It registers no application functions.
var database = new Database();

await RequireErrorAsync("ST_AsText(ST_Point(1, 2))", "ExtensionNotLoaded").ConfigureAwait(false);

_ = await database.ExecuteSqlAsync("LOAD spatial", CancellationToken.None).ConfigureAwait(false);

const string shapes = """
    SELECT ST_AsText(ST_Point(1, 2)) AS point,
           ST_Intersects(ST_Point(0, 1), ST_GeomFromText('POLYGON ((0 0, 2 0, 2 2, 0 2, 0 0))')) AS touches,
           ST_Contains(ST_GeomFromText('POLYGON ((0 0, 2 0, 2 2, 0 2, 0 0))'), ST_Point(0, 1)) AS contains
    """;

var shape = await database.Current.QuerySql(shapes, CancellationToken.None).SingleAsync().ConfigureAwait(false);

if (shape["point"] is not "POINT (1 2)" || shape["touches"] is not true || shape["contains"] is not false)
{
    throw new InvalidOperationException("The spatial functions returned an unexpected result.");
}

_ = await database.ExecuteSqlAsync("CREATE TABLE articles (id INTEGER PRIMARY KEY, body VARCHAR)", CancellationToken.None).ConfigureAwait(false);

_ = await database.ExecuteSqlAsync("INSERT INTO articles VALUES (1, 'quick brown fox'), (2, 'green hare')", CancellationToken.None).ConfigureAwait(false);

_ = await database.ExecuteSqlAsync("PRAGMA create_fts_index('articles', 'id', 'body')", CancellationToken.None).ConfigureAwait(false);

var found = await database.Current.QuerySql("SELECT id FROM articles WHERE fts_main_articles.match_bm25(id, 'fox') IS NOT NULL", CancellationToken.None).SingleAsync().ConfigureAwait(false);

if (found["id"] is not 1)
{
    throw new InvalidOperationException("The search returned an unexpected result.");
}

// The scalar function of the other application is not available here.
await RequireErrorAsync("app_double_it(4)", "ExtensionNotBundled").ConfigureAwait(false);

if (RuntimeFeature.IsDynamicCodeSupported || Directory.GetFiles(AppContext.BaseDirectory, "*.dll").Length != 0)
{
    throw new InvalidOperationException("Publish this application with Native AOT. It must not generate code or load libraries.");
}

await Console.Out.WriteLineAsync("Minimal spatial and search application passed.").ConfigureAwait(false);

async Task RequireErrorAsync(string expression, string code)
{
    try
    {
        _ = await database.Current.QuerySql($"SELECT {expression} AS v", CancellationToken.None).ToArrayAsync().ConfigureAwait(false);
    }
    catch (FormatException error) when (error.Message.StartsWith(code, StringComparison.Ordinal))
    {
        return;
    }

    throw new InvalidOperationException($"Expected {code} for {expression}.");
}
