// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures footer-only metadata reading.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Input size = {_file.Length} bytes")]
public class ParquetScopedMetadataBenchmarks
{
    /// <summary>Encoded fixture shared across iterations.</summary>
    private byte[] _file = [];

    /// <summary>Encodes the 1,024 input rows outside the measured loop.</summary>
    /// <returns>The fixture initialization task.</returns>
    [GlobalSetup]
    public async Task Setup() => _file = await new ParquetWriteBenchmarks().Write();

    /// <summary>Queries and materializes schema metadata.</summary>
    /// <returns>The selected rows.</returns>
    [Benchmark]
    public async Task<List<IReadOnlyDictionary<string, object?>>> Query()
    {
        await using var stream = new MemoryStream(_file, writable: false);
        var rows = new List<IReadOnlyDictionary<string, object?>>();
        await foreach (var row in stream.QuerySchemaAsync("WITH metadata AS (SELECT name, type FROM parquet_schema('input')) SELECT * FROM metadata", CancellationToken.None))
        {
            rows.Add(row);
        }

        return rows;
    }
}
