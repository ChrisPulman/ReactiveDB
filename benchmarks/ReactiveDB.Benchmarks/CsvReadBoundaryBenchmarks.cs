// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures streamed parsing of escaped fields and embedded line breaks.</summary>
[MemoryDiagnoser]
public class CsvReadBoundaryBenchmarks
{
    /// <summary>Input spanning the parser buffer with escaped quotes and embedded terminators.</summary>
    private static readonly string Input = $"\"{new string('x', 8191)}\"\"tail\",\"a\r\nb\"\r\nlast,,\"\"\r";

    /// <summary>Materializes parsed records so all fields and boundaries are consumed.</summary>
    /// <returns>The complete parsed rows.</returns>
    [Benchmark]
    public async Task<string?[][]> ReadQuotedRecords()
    {
        using var reader = new StringReader(Input);
        return await Csv.ReadAsync(reader, CancellationToken.None).ToArrayAsync();
    }
}
