// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures materialized dictionary ingestion.</summary>
[MemoryDiagnoser]
public class CsvHeaderBenchmarks
{
    /// <summary>Reads and materializes records with header mapping.</summary>
    /// <returns>Materialized dictionaries.</returns>
    [Benchmark]
    public async Task<IReadOnlyDictionary<string, string?>[]> Read()
    {
        using var reader = new StringReader("id,name\n1,first\n2,second\n");
        return await CsvDictionaries.ReadAsync(reader, CsvOptions.Default, CancellationToken.None).ToArrayAsync();
    }
}
