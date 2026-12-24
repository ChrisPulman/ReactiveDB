// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares sequential and indexed reads of the final block in an Avro container.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Avro tail-block read")]
public class AvroIndexBenchmarks
{
    /// <summary>Number of source records.</summary>
    private const int RecordCount = 4096;

    /// <summary>Records stored in each block.</summary>
    private const int BlockRecords = 256;

    /// <summary>Ordinal of the first record in the final block.</summary>
    private const int TailStart = RecordCount - BlockRecords;

    /// <summary>Record field used for checksum verification.</summary>
    private const string Id = "id";

    /// <summary>Record schema for the benchmark container.</summary>
    private const string Schema = """
        {"type":"record","name":"Reading","fields":[{"name":"id","type":"long"}]}
        """;

    /// <summary>Container bytes prepared once outside measurement.</summary>
    private byte[] _container = [];

    /// <summary>Immutable index built once outside measurement.</summary>
    private AvroFileIndex _index = null!;

    /// <summary>Builds the container and verifies that both paths read the same final block.</summary>
    /// <returns>Preparation completion.</returns>
    /// <exception cref="InvalidOperationException">The index or either checksum differs from the fixture.</exception>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        await using var stream = new MemoryStream();
        await AvroFile.WriteAsync(stream, Schema, Records(), AvroCodec.None, BlockRecords, CancellationToken.None);
        _container = stream.ToArray();
        _index = await AvroFile.ReadIndexAsync(stream, CancellationToken.None);
        var tail = _index.Blocks[^1];
        if (_index.RecordCount != RecordCount || tail.FirstRecord != TailStart || tail.RecordCount != BlockRecords)
        {
            throw new InvalidOperationException("Unexpected Avro block index.");
        }

        const int divisor = 2;
        const long expected = (long)(TailStart + RecordCount - 1) * BlockRecords / divisor;
        if (await SequentialAsync() != expected || await IndexedAsync() != expected)
        {
            throw new InvalidOperationException("Avro tail-block checksum did not match.");
        }
    }

    /// <summary>Decodes from the beginning and sums only the records in the final block.</summary>
    /// <returns>Final-block checksum.</returns>
    [Benchmark(Baseline = true)]
    public async Task<long> SequentialAsync()
    {
        await using var source = new MemoryStream(_container, writable: false);
        long sum = 0;
        var position = 0;
        await foreach (var record in AvroFile.ReadAsync(source, CancellationToken.None))
        {
            if (position >= TailStart)
            {
                sum += (long)record[Id]!;
            }

            position++;
        }

        return sum;
    }

    /// <summary>Seeks directly to the final block using the prepared index.</summary>
    /// <returns>Final-block checksum.</returns>
    [Benchmark]
    public async Task<long> IndexedAsync()
    {
        await using var source = new MemoryStream(_container, writable: false);
        long sum = 0;
        await foreach (var record in AvroFile.ReadBlockAsync(source, _index, _index.Blocks.Count - 1, CancellationToken.None))
        {
            sum += (long)record[Id]!;
        }

        return sum;
    }

    /// <summary>Creates monotonically numbered records for the fixture.</summary>
    /// <returns>Records in file order.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Records()
    {
        await Task.CompletedTask.ConfigureAwait(false);
        for (var index = 0; index < RecordCount; index++)
        {
            yield return new Dictionary<string, object?> { [Id] = (long)index };
        }
    }
}
