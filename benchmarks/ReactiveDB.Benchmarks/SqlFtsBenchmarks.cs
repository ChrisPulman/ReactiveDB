// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures SQL indexed full-text search and index rebuilding.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("SQL full-text search")]
public class SqlFtsBenchmarks
{
    /// <summary>Number of indexed telemetry articles.</summary>
    private const int ArticleCount = 4096;

    /// <summary>Index creation statement shared by setup and rebuild measurements.</summary>
    private const string CreateIndex = "PRAGMA create_fts_index('articles','id','body',overwrite=1)";

    /// <summary>Database containing indexed articles.</summary>
    private Database _database = null!;

    /// <summary>Creates the telemetry corpus and its full-text index outside measurement.</summary>
    /// <returns>Setup completion.</returns>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        _database = new();
        _ = await _database.ExecuteSqlAsync("CREATE TABLE articles (id INTEGER, body VARCHAR)", CancellationToken.None);
        _ = await _database.ExecuteSqlAsync(
            $"INSERT INTO articles SELECT CAST(i AS INTEGER), CASE WHEN i % 2 = 0 THEN 'telemetry sensor reading' ELSE 'maintenance service report' END FROM range({ArticleCount}) t(i)",
            CancellationToken.None);
        _ = await _database.ExecuteSqlAsync(CreateIndex, CancellationToken.None);
    }

    /// <summary>Materializes articles matching an indexed telemetry term in the WHERE clause.</summary>
    /// <returns>All matching article rows.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> IndexedSearch() =>
        _database.Current.QuerySql(
            "SELECT id FROM articles WHERE fts_main_articles.match_bm25(id, 'telemetry') IS NOT NULL",
            CancellationToken.None).ToArrayAsync();

    /// <summary>Replaces the full-text index over the same article corpus.</summary>
    /// <returns>Rebuild completion.</returns>
    [Benchmark]
    public async Task RebuildIndex() =>
        _ = await _database.ExecuteSqlAsync(CreateIndex, CancellationToken.None);
}
