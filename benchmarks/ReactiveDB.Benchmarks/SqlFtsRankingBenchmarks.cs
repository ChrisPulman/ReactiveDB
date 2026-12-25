// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares SQL BM25 defaults, named ranking options and field restriction.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("SQL BM25 ranking over 1024 documents")]
public class SqlFtsRankingBenchmarks
{
    /// <summary>Number of documents shared by every ranking variant.</summary>
    private const int DocumentCount = 1024;

    /// <summary>Default ranking query.</summary>
    private const string DefaultQuery = "SELECT fts_main_articles.match_bm25(id, 'telemetry sensor') AS score FROM articles";

    /// <summary>Ranking query with explicit saturation, normalization and conjunction.</summary>
    private const string NamedQuery = "SELECT fts_main_articles.match_bm25(id, 'telemetry sensor', k:=1.8, b:=0.5, conjunctive:=true) AS score FROM articles";

    /// <summary>Ranking query restricted to the indexed title field.</summary>
    private const string RestrictedQuery = "SELECT fts_main_articles.match_bm25(id, 'telemetry sensor', fields:='title') AS score FROM articles";

    /// <summary>Database holding the shared indexed corpus.</summary>
    private Database _database = null!;

    /// <summary>Creates the corpus and index, then checks identical non-null match counts.</summary>
    /// <returns>Setup completion.</returns>
    /// <exception cref="InvalidOperationException">A variant selected unexpected documents.</exception>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        _database = new();
        _ = await _database.ExecuteSqlAsync("CREATE TABLE articles (id INTEGER, title VARCHAR, body VARCHAR)", CancellationToken.None);
        _ = await _database.ExecuteSqlAsync(
            "INSERT INTO articles SELECT CAST(i AS INTEGER), CASE WHEN i % 2 = 0 THEN 'telemetry sensor' ELSE 'maintenance service' END, "
            + "CASE WHEN i % 4 = 0 THEN 'telemetry sensor telemetry sensor reading' WHEN i % 2 = 0 THEN 'telemetry sensor reading' "
            + $"ELSE 'maintenance service report' END FROM range({DocumentCount}) t(i)",
            CancellationToken.None);
        _ = await _database.ExecuteSqlAsync("PRAGMA create_fts_index('articles','id','title','body')", CancellationToken.None);
        var defaults = await DefaultRanking();
        var named = await NamedOptions();
        var restricted = await TitleOnly();
        const int divisor = 2;
        if (defaults.Matches != DocumentCount / divisor || named.Matches != defaults.Matches || restricted.Matches != defaults.Matches)
        {
            throw new InvalidOperationException("BM25 benchmark variants must match the same half of the corpus.");
        }
    }

    /// <summary>Evaluates and consumes scores using the default ranking options.</summary>
    /// <returns>Non-null match count and accumulated relevance.</returns>
    [Benchmark(Baseline = true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task<(int Matches, double Score)> DefaultRanking() => ConsumeAsync(DefaultQuery);

    /// <summary>Evaluates and consumes scores using named ranking options.</summary>
    /// <returns>Non-null match count and accumulated relevance.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task<(int Matches, double Score)> NamedOptions() => ConsumeAsync(NamedQuery);

    /// <summary>Evaluates and consumes scores using only the indexed title field.</summary>
    /// <returns>Non-null match count and accumulated relevance.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task<(int Matches, double Score)> TitleOnly() => ConsumeAsync(RestrictedQuery);

    /// <summary>Consumes every projected score without measuring corpus or index creation.</summary>
    /// <param name="sql">Ranking query to execute.</param>
    /// <returns>Non-null match count and accumulated relevance.</returns>
    private async Task<(int Matches, double Score)> ConsumeAsync(string sql)
    {
        var matches = 0;
        var score = 0.0;
        await foreach (var row in _database.Current.QuerySql(sql, CancellationToken.None))
        {
            if (row["score"] is not double value)
            {
                continue;
            }

            matches++;
            score += value;
        }

        return (matches, score);
    }
}
