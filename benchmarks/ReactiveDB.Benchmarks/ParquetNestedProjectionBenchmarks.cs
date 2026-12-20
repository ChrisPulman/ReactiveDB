// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares direct nested projection with equivalent full materialization.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("File bytes = {_file.Length}")]
public class ParquetNestedProjectionBenchmarks
{
    /// <summary>Number of nested rows.</summary>
    private const int RowCount = 1024;

    /// <summary>Encoded input reused across iterations.</summary>
    private byte[] _file = [];

    /// <summary>Writes a narrow integer and a large unused sibling outside measurement.</summary>
    /// <returns>Setup completion.</returns>
    [GlobalSetup]
    public async Task Setup()
    {
        await using var stream = new MemoryStream();
        ParquetField[] fields = [ParquetField.Struct("g", [ParquetField.Scalar("x", typeof(int)), ParquetField.Scalar("payload", typeof(string))])];
        _ = await Parquet.WriteFieldsAsync(Rows(), fields, stream, CancellationToken.None);
        _file = stream.ToArray();
    }

    /// <summary>Reads and reconstructs all siblings before evaluating the expression.</summary>
    /// <returns>A checksum of selected values.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<int> FullMaterialization() => QueryAsync("SELECT (g.x) FROM read_parquet('input')");

    /// <summary>Reads only the physical integer leaf with its ancestor levels.</summary>
    /// <returns>The same checksum.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<int> Projected() => QueryAsync("SELECT g.x FROM read_parquet('input')");

    /// <summary>Creates a nested payload with a wide unused string.</summary>
    /// <returns>Input rows.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Rows()
    {
        await Task.CompletedTask;
        var payload = new string('x', RowCount);
        for (var index = 0; index < RowCount; index++)
        {
            yield return new Dictionary<string, object?> { ["g"] = new Dictionary<string, object?> { ["x"] = index, ["payload"] = payload } };
        }
    }

    /// <summary>Executes and consumes a query.</summary>
    /// <param name="sql">Query text.</param>
    /// <returns>Sum of selected integers.</returns>
    private async Task<int> QueryAsync(string sql)
    {
        await using var stream = new MemoryStream(_file, writable: false);
        var sum = 0;
        await foreach (var row in Parquet.QueryParquetAsync(stream, sql, CancellationToken.None))
        {
            foreach (var value in row.Values)
            {
                sum += (int)value!;
            }
        }

        return sum;
    }
}
