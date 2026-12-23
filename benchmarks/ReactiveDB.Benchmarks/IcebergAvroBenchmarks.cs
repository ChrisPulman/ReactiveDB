// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares direct logical Avro decoding with Iceberg manifest-driven reads of the same payload.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Iceberg Avro telemetry scan")]
public class IcebergAvroBenchmarks
{
    /// <summary>Number of telemetry records.</summary>
    private const int RowCount = 4096;

    /// <summary>Logical telemetry schema.</summary>
    private const string DataSchema = """
        {"type":"record","name":"Telemetry","fields":[{"name":"id","type":"long"},
        {"name":"date","type":{"type":"int","logicalType":"date"}}]}
        """;

    /// <summary>Minimal manifest list schema.</summary>
    private const string ListSchema = """
        {"type":"record","name":"ListEntry","fields":[{"name":"manifest_path","type":"string"}]}
        """;

    /// <summary>Minimal data manifest schema.</summary>
    private const string ManifestSchema = """
        {"type":"record","name":"Entry","fields":[{"name":"status","type":"int"},
        {"name":"data_file","type":{"type":"record","name":"File","fields":[
        {"name":"file_path","type":"string"},{"name":"file_format","type":"string"},
        {"name":"record_count","type":"long"},{"name":"file_size_in_bytes","type":"long"}]}}]}
        """;

    /// <summary>Files resolved in memory with no test-helper dependency.</summary>
    private readonly Dictionary<string, byte[]> _files = [];

    /// <summary>Produces physical values consumed by the logical decoder.</summary>
    /// <returns>Telemetry record stream.</returns>
    public static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Records()
    {
        await Task.CompletedTask.ConfigureAwait(false);
        const int unixDay = 20_000;
        for (var index = 0; index < RowCount; index++)
        {
            yield return new Dictionary<string, object?> { ["id"] = (long)index, ["date"] = unixDay };
        }
    }

    /// <summary>Encodes data, manifest and manifest list independently and verifies equivalent results.</summary>
    /// <returns>Setup completion.</returns>
    /// <exception cref="InvalidOperationException">Iceberg changes the decoded telemetry values.</exception>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        await using var data = new MemoryStream();
        await AvroFile.WriteAsync(data, DataSchema, Records(), AvroCodec.None, CancellationToken.None);
        _files["data"] = data.ToArray();
        IReadOnlyDictionary<string, object?>[] entries = [new Dictionary<string, object?>
        {
            ["status"] = 0,
            ["data_file"] = new Dictionary<string, object?> { ["file_path"] = "data", ["file_format"] = "AVRO", ["record_count"] = (long)RowCount, ["file_size_in_bytes"] = data.Length },
        }];
        IReadOnlyDictionary<string, object?>[] lists = [new Dictionary<string, object?> { ["manifest_path"] = "manifest" }];
        await using var manifest = new MemoryStream();
        await using var list = new MemoryStream();
        await AvroFile.WriteAsync(manifest, ManifestSchema, entries.ToAsyncEnumerable(), AvroCodec.None, CancellationToken.None);
        await AvroFile.WriteAsync(list, ListSchema, lists.ToAsyncEnumerable(), AvroCodec.None, CancellationToken.None);
        _files["manifest"] = manifest.ToArray();
        _files["list"] = list.ToArray();
        var direct = await Direct();
        var iceberg = await ThroughIceberg();
        if (direct.Length != RowCount || iceberg.Length != RowCount)
        {
            throw new InvalidOperationException("Unexpected Iceberg Avro record count.");
        }

        for (var index = 0; index < RowCount; index++)
        {
            if (!Equals(direct[index]["id"], (long)index) || !Equals(iceberg[index]["id"], direct[index]["id"])
                || direct[index]["date"] is not DateOnly || !Equals(iceberg[index]["date"], direct[index]["date"]))
            {
                throw new InvalidOperationException("Unexpected Iceberg Avro logical value.");
            }
        }
    }

    /// <summary>Materializes the data file using the direct logical Avro reader.</summary>
    /// <returns>Decoded logical telemetry.</returns>
    [Benchmark(Baseline = true)]
    public async Task<IReadOnlyDictionary<string, object?>[]> Direct()
    {
        await using var stream = new MemoryStream(_files["data"], writable: false);
        return await AvroFile.ReadLogicalAsync(stream, CancellationToken.None).ToArrayAsync();
    }

    /// <summary>Materializes the identical data through Iceberg manifest discovery and format dispatch.</summary>
    /// <returns>Decoded logical telemetry.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> ThroughIceberg() =>
        IcebergTable.ReadAsync(new(1, "list", null), Resolve, CancellationToken.None).ToArrayAsync();

    /// <summary>Opens a fresh caller-independent stream for the requested in-memory file.</summary>
    /// <param name="path">Manifest or data path.</param>
    /// <param name="token">Resolution cancellation.</param>
    /// <returns>Fresh readable stream.</returns>
    private ValueTask<Stream> Resolve(string path, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        return ValueTask.FromResult<Stream>(new MemoryStream(_files[path], writable: false));
    }
}
