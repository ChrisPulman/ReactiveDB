// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Validates statement-local ranking arguments.</summary>
public sealed class SqlFtsOptionSyntaxTests
{
    /// <summary>Rejects malformed, duplicate and row-dependent options.</summary>
    /// <param name="arguments">Invalid SQL argument list.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("")]
    [Arguments("id")]
    [Arguments("k:=2")]
    [Arguments("id, b:=1")]
    [Arguments("id, 'fox',")]
    [Arguments("id, 'fox', nope:=1")]
    [Arguments("id, 'fox', NULL, 1, 0, true, false")]
    [Arguments("id, 'fox', b:=1, B:=0")]
    [Arguments("id, 'fox', NULL, fields:='body'")]
    [Arguments("id, 'fox', k:=1, 0.5")]
    [Arguments("id, 'fox', k:=id")]
    [Arguments("id, 'fox', b:=random()")]
    public async Task RejectsOptions(string arguments)
    {
        var db = await CreateAsync();
        var sql = $"SELECT fts_main_docs.match_bm25({arguments}) AS score FROM docs";
        await Assert.That(async () => await db.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }

    /// <summary>Named and positional options resolve independently for each expression.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ConstantExpressions()
    {
        var db = await CreateAsync();
        const string sql = "SELECT fts_main_docs.match_bm25(id, body, NULL, B=0.25+0.5, K:=1.2, conjunctive:=true) AS tuned, "
            + "fts_main_docs.match_bm25(id, body) AS standard FROM docs";
        var row = await db.Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["tuned"]).IsNotNull();
        await Assert.That(row["tuned"]).IsEqualTo(row["standard"]);
    }

    /// <summary>Creates a single searchable document.</summary>
    /// <returns>Indexed database.</returns>
    private static async Task<Database> CreateAsync()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE docs(id INTEGER, body VARCHAR)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO docs VALUES (1,'fox')", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("PRAGMA create_fts_index('docs','id','body')", CancellationToken.None);
        return db;
    }
}
