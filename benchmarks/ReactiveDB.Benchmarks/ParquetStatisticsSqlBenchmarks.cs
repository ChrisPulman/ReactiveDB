// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures materialized column statistics SQL projections.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Column statistics SQL")]
public class ParquetStatisticsSqlBenchmarks
{
    /// <summary>Captured file fixture.</summary>
    private byte[] _file = [];

    /// <summary>Creates a file outside the measured operation.</summary>
    /// <returns>Setup completion.</returns>
    [GlobalSetup]
    public async Task Setup()
    {
        await using var stream = new MemoryStream();
        await Parquet.WriteAsync(Rows(), new Dictionary<string, Type> { ["x"] = typeof(int) }, stream, default);
        _file = stream.ToArray();
    }

    /// <summary>Materializes the metadata function projection.</summary>
    /// <returns>Projected rows.</returns>
    [Benchmark]
    public async Task<IReadOnlyDictionary<string, object?>[]> Query()
    {
        await using var stream = new MemoryStream(_file);
        const string sql = "SELECT column_id, stats_null_count, stats_distinct_count, stats_min_value, stats_max_value, "
            + "min_is_exact, max_is_exact, encodings FROM parquet_metadata('input')";
        return await stream.QueryParquetAsync(sql, default).ToArrayAsync();
    }

    /// <summary>Produces one integer row.</summary>
    /// <returns>Fixture rows.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Rows()
    {
        await Task.CompletedTask;
        yield return new Dictionary<string, object?> { ["x"] = 1 };
    }
}
