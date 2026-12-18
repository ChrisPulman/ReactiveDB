// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures reader-bound CSV projection.</summary>
[MemoryDiagnoser]
public class CsvInferenceBenchmarks
{
    /// <summary>Materializes the query output.</summary>
    /// <returns>Selected rows.</returns>
    [Benchmark]
    public async Task<IReadOnlyDictionary<string, object?>[]> Query()
    {
        using var reader = new StringReader("id,name\n1,first\n2,second\n");

        return await reader.QueryCsvAutoAsync("SELECT name FROM read_csv_auto('input')", CancellationToken.None).ToArrayAsync();
    }
}
