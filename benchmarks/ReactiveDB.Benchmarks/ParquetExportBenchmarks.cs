// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures complete atomic file publication.</summary>
[MemoryDiagnoser]
public class ParquetExportBenchmarks
{
    /// <summary>Publishes and materializes a file.</summary>
    /// <returns>Published file bytes.</returns>
    [Benchmark]
    public async Task<byte[]> Export()
    {
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.parquet");
        try
        {
            await Parquet.ExportAsync(Rows(), new Dictionary<string, Type> { ["value"] = typeof(int) }, path, CancellationToken.None);
            return await File.ReadAllBytesAsync(path);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Produces one row.</summary>
    /// <returns>Input rows.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Rows()
    {
        await Task.CompletedTask;
        yield return new Dictionary<string, object?> { ["value"] = 1 };
    }
}
