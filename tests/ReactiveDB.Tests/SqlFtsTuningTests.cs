// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks SQL BM25 saturation, normalization and adjacent-term matching options.</summary>
public sealed class SqlFtsTuningTests
{
    /// <summary>The projected relevance column.</summary>
    private const string Score = "score";

    /// <summary>Absolute tolerance for independently calculated scores.</summary>
    private const double Tolerance = 1e-12;

    /// <summary>Positional options and named boundary values produce known relevance scores.</summary>
    /// <param name="options">Arguments following the query.</param>
    /// <param name="firstFactor">Expected first-document frequency factor.</param>
    /// <param name="secondFactor">Expected second-document frequency factor.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(",NULL,1.2,0.75,true", 2.2 / 1.75, 4.4 / 3.65)]
    [Arguments(",k:=0,b:=0", 1.0, 1.0)]
    [Arguments(",b=0", 1.0, 4.4 / 3.2)]
    [Arguments(",b=1", 2.2 / 1.6, 4.4 / 3.8)]
    [Arguments(",k:=1e300,b:=1", 2.0, 2.0 / 1.5)]
    public async Task TuningProducesKnownScores(string options, double firstFactor, double secondFactor)
    {
        var db = await CreateAsync();
        var sql = $"SELECT fts_main_docs.match_bm25(id,'fox'{options}) AS score FROM docs ORDER BY id";
        var rows = await db.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        const int documentCount = 4;
        await Assert.That(rows.Length).IsEqualTo(documentCount);
        var first = Convert.ToDouble(rows[0][Score]);
        var second = Convert.ToDouble(rows[1][Score]);
        const int inverseRatio = 2;
        var idf = Math.Log10(inverseRatio);
        await Assert.That(double.IsFinite(first)).IsTrue();
        await Assert.That(double.IsFinite(second)).IsTrue();
        await Assert.That(Math.Abs(first - (idf * firstFactor)) < Tolerance).IsTrue();
        await Assert.That(Math.Abs(second - (idf * secondFactor)) < Tolerance).IsTrue();
        await Assert.That(rows[2][Score]).IsNull();
        await Assert.That(rows[3][Score]).IsNull();
    }

    /// <summary>Boolean and integer modes control adjacent terms while explicit operators retain precedence.</summary>
    /// <param name="query">Full-text query.</param>
    /// <param name="mode">SQL conjunctive option.</param>
    /// <param name="expected">Ordered matching identifiers.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("fox red", "false", "1,2,3")]
    [Arguments("fox red", "true", "2")]
    [Arguments("fox red", "0", "1,2,3")]
    [Arguments("fox red", "1", "2")]
    [Arguments("fox red", "CAST(0 AS BIGINT)", "1,2,3")]
    [Arguments("fox red", "CAST(1 AS BIGINT)", "2")]
    [Arguments("fox OR red AND whale", "false", "1,2,3")]
    [Arguments("fox OR red AND whale", "true", "1,2,3")]
    [Arguments("(fox OR red) AND whale", "false", "3")]
    [Arguments("(fox OR red) AND whale", "true", "3")]
    public async Task MatchingModePreservesExplicitBooleanOperators(string query, string mode, string expected)
    {
        var db = await CreateAsync();
        var sql = $"SELECT id FROM docs WHERE fts_main_docs.match_bm25(id,'{query}',conjunctive:={mode}) IS NOT NULL ORDER BY id";
        var rows = await db.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(string.Join(',', Array.ConvertAll(rows, static row => row["id"]))).IsEqualTo(expected);
    }

    /// <summary>Malformed numeric and Boolean options fail with the SQL-facing exception type.</summary>
    /// <param name="options">Invalid named search arguments.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("k:=-1")]
    [Arguments("k:='invalid'")]
    [Arguments("k:=CAST('NaN' AS DOUBLE)")]
    [Arguments("k:=CAST('Infinity' AS DOUBLE)")]
    [Arguments("b:=1.01")]
    [Arguments("b:=-1")]
    [Arguments("b:=CAST('NaN' AS DOUBLE)")]
    [Arguments("conjunctive:=2")]
    [Arguments("conjunctive:=-1")]
    [Arguments("conjunctive:='true'")]
    [Arguments("conjunctive:=NULL")]
    public async Task InvalidOptionsThrowFormatException(string options)
    {
        var db = await CreateAsync();
        var sql = $"SELECT fts_main_docs.match_bm25(id,'fox',{options}) AS score FROM docs";
        await Assert.That(async () => await db.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }

    /// <summary>Creates a corpus with average length two and two documents containing fox.</summary>
    /// <returns>The indexed database.</returns>
    private static async Task<Database> CreateAsync()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE docs(id INTEGER,body VARCHAR)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO docs VALUES(1,'fox'),(2,'fox fox red'),(3,'red whale'),(4,'owl whale')", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("PRAGMA create_fts_index('docs','id','body')", CancellationToken.None);
        return db;
    }
}
