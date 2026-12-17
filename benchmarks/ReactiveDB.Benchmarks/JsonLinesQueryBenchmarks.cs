// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Materializes queries over JSON stream records.</summary>
[MemoryDiagnoser]
public class JsonLinesQueryBenchmarks
{
    /// <summary>Maximum record bytes.</summary>
    private const int RecordLimit = 100;

    /// <summary>Serialized rows.</summary>
    private static readonly byte[] Input = "1\n2\n3"u8.ToArray();

    /// <summary>Explicit column map.</summary>
    private static readonly IReadOnlyDictionary<string, Func<int, object?>> Columns = new Dictionary<string, Func<int, object?>> { ["value"] = static value => value };

    /// <summary>Reads and materializes the aggregate value.</summary>
    /// <returns>Aggregate.</returns>
    [Benchmark]
    public async Task<object?> Aggregate()
    {
        await using var stream = new MemoryStream(Input);
        var rows = await stream.QueryJsonLinesAsync(
            JsonLinesQueryBenchmarkContext.Default.Int32,
            Columns,
            RecordLimit,
            "SELECT SUM(value) AS result FROM read_ndjson('input')",
            CancellationToken.None).ToArrayAsync();
        return rows[0]["result"];
    }
}
