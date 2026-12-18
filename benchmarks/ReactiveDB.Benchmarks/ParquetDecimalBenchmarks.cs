// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
// Embedded Apache parquet-testing fixture bytes retain Apache-2.0 terms.
// See tests/ReactiveDB.Tests/Fixtures/ParquetDecimal/PROVENANCE.md and LICENSE.txt.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures materialized decimal reads from independent binary data.</summary>
[MemoryDiagnoser]
public class ParquetDecimalBenchmarks
{
    /// <summary>Reads and sums every decoded decimal.</summary>
    /// <returns>The materialized decimal sum.</returns>
    [Benchmark]
    public async Task<decimal> Read()
    {
        await using var stream = new MemoryStream(Convert.FromBase64String(
        "UEFSMRUAFaoCFaoCLBUwFQAVBhUGAAACAAAAMAEBAAAAZAIAAAAAyAIAAAABLAIAAAABkAIAAAAB9AIAAAACWAIAAAACvAIAAAADIAIAAAADhAIAAAAD6AIA"
        + "AAAETAIAAAAEsAIAAAAFFAIAAAAFeAIAAAAF3AIAAAAGQAIAAAAGpAIAAAAHCAIAAAAHbAIAAAAH0AIAAAAINAIAAAAImAIAAAAI/AIAAAAJYBUMGQUZGAV2"
        + "YWx1ZRUAFjAW0AIW0AImCAAVAhksNQAYBnNjaGVtYRUCABUMJQIYBXZhbHVlJQoVBBUIFQwAFjAZHBkcJggcFQwZBRkYBXZhbHVlFQAWMBbQAhbQAiYIAAAW"
        + "0AIWMAAoJkhWUiA1LjMuMC85IChsaW51eF9nbGliYzIuNS14NjQtNjRiaXQpAHcAAABQQVIx"));
        var sum = 0M;
        await foreach (var row in Parquet.ReadAsync(stream, CancellationToken.None))
        {
            foreach (var value in row.Values)
            {
                sum += (decimal)value!;
            }
        }

        return sum;
    }
}
