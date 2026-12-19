// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures footer metadata encoding and snapshot allocations without page costs.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Entries = {Entries}")]
public class ParquetWriteMetadataBenchmarks
{
    /// <summary>Cached writer choices.</summary>
    private ParquetWriteOptions _options = new();

    /// <summary>Gets or sets the metadata entry count.</summary>
    [Params(0, 16, 128)]
    public int Entries { get; set; }

    /// <summary>Creates caller-owned metadata outside the timed operation.</summary>
    [GlobalSetup]
    public void Setup()
    {
        var entries = new List<KeyValuePair<string, byte[]?>>();
        const int ValueLength = 256;
        for (var index = 0; index < Entries; index++)
        {
            entries.Add(new($"key{index}", new byte[ValueLength]));
        }

        _options = new ParquetWriteOptions { KeyValueMetadata = entries };
    }

    /// <summary>Writes an empty file with the configured footer.</summary>
    /// <returns>Written file length.</returns>
    [Benchmark]
    public async Task<long> Write()
    {
        await using var output = new MemoryStream();
        await Parquet.WriteAsync(AsyncEnumerable.Empty<IReadOnlyDictionary<string, object?>>(), new Dictionary<string, Type> { ["x"] = typeof(int) }, output, _options, CancellationToken.None);
        return output.Length;
    }
}
