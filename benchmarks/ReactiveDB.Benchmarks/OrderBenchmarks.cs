// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares two ways to fetch the first ten rows of a two-key order.</summary>
[MemoryDiagnoser]
public class OrderBenchmarks
{
    /// <summary>Number of input rows.</summary>
    private const int RowCount = 10_000;

    /// <summary>Output page length.</summary>
    private const int PageSize = 10;

    /// <summary>Number of buckets in the primary sort key.</summary>
    private const int Buckets = 31;

    /// <summary>Ordering shared by both plans.</summary>
    private const string Query = "SELECT id FROM rows ORDER BY bucket DESC, id ASC";

    /// <summary>Sort and projection accessors.</summary>
    private static readonly Dictionary<string, Func<int, object?>> Columns = new() { ["id"] = static value => value, ["bucket"] = static value => value % Buckets };

    /// <summary>Sorts all rows before stopping the consumer after the page.</summary>
    /// <returns>Page checksum.</returns>
    [Benchmark(Baseline = true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task<int> FullSort() => ReadPageAsync(Query);

    /// <summary>Pushes the page size into the SQL plan.</summary>
    /// <returns>Page checksum.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task<int> BoundedSort() => ReadPageAsync($"{Query} LIMIT 10");

    /// <summary>Consumes the same output from each plan.</summary>
    /// <param name="sql">Query text.</param>
    /// <returns>Page checksum.</returns>
    private static async Task<int> ReadPageAsync(string sql)
    {
        var count = 0;
        var sum = 0;
        await foreach (var row in Rows().QuerySql(sql, Columns).ConfigureAwait(false))
        {
            sum += (int)row["id"]!;
            count++;
            if (count == PageSize)
            {
                break;
            }
        }

        return sum;
    }

    /// <summary>Generates interleaved keys without materializing the input.</summary>
    /// <returns>Input values.</returns>
    private static async IAsyncEnumerable<int> Rows()
    {
        await Task.CompletedTask.ConfigureAwait(false);
        for (var index = RowCount; index > 0; index--)
        {
            yield return index;
        }
    }
}
