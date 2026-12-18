// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures reader-bound CSV projection.</summary>
[MemoryDiagnoser]
public class CsvAutoQueryBenchmarks
{
    /// <summary>Materializes the query output.</summary>
    /// <returns>Selected rows.</returns>
    [Benchmark]
    public async Task<IReadOnlyDictionary<string, object?>[]> Query()
    {
        using var reader = new StringReader("name\nfirst\nsecond\n");
        var schema = new Dictionary<string, Func<string, object?>> { ["name"] = static value => value };
        return await reader.QueryCsvAutoAsync("SELECT name FROM read_csv_auto('input')", schema, CancellationToken.None).ToArrayAsync();
    }
}
