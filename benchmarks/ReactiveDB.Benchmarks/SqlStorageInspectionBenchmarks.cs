// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares full storage metadata with a projected table-function query for IoT events.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("SQL storage inspection")]
public class SqlStorageInspectionBenchmarks
{
    /// <summary>Database containing deterministic sensor events.</summary>
    private readonly Database _database = new();

    /// <summary>Gets or sets the number of sensor events.</summary>
    [Params(100, 10_000)]
    public int Rows { get; set; }

    /// <summary>Populates events and verifies both metadata paths report each column's row count.</summary>
    /// <returns>Setup completion.</returns>
    /// <exception cref="InvalidOperationException">Storage metadata has unexpected columns or counts.</exception>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        _ = await _database.ExecuteSqlAsync("CREATE TABLE events (sensor_id BIGINT, reading DOUBLE)", CancellationToken.None).ConfigureAwait(false);
        _ = await _database.ExecuteSqlAsync($"INSERT INTO events SELECT i % 64, (i % 1000) / 10.0 FROM range({Rows}) r(i)", CancellationToken.None).ConfigureAwait(false);
        foreach (var result in new[] { await PragmaAsync().ConfigureAwait(false), await ProjectedAsync().ConfigureAwait(false) })
        {
            if (result.Length != 2
                || !Array.Exists(result, static row => Equals(row["column_name"], "sensor_id"))
                || !Array.Exists(result, static row => Equals(row["column_name"], "reading"))
                || !Equals(result[0]["count"], (long)Rows) || !Equals(result[1]["count"], (long)Rows))
            {
                throw new InvalidOperationException("Unexpected IoT storage metadata columns or row counts.");
            }
        }
    }

    /// <summary>Materializes all storage inspection fields.</summary>
    /// <returns>Storage metadata rows.</returns>
    [Benchmark(Baseline = true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> PragmaAsync() =>
        _database.Current.QuerySql("PRAGMA storage_info('events')", CancellationToken.None).ToArrayAsync().AsTask();

    /// <summary>Materializes only column names and counts through the table function.</summary>
    /// <returns>Projected storage metadata rows.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> ProjectedAsync() =>
        _database.Current.QuerySql("SELECT column_name, count FROM pragma_storage_info('events')", CancellationToken.None).ToArrayAsync().AsTask();
}
