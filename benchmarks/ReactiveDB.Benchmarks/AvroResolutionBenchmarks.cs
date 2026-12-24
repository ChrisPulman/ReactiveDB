// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares physical decoding of wide Avro records with reader-schema projection.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Wide Avro reader-schema projection")]
public class AvroResolutionBenchmarks
{
    /// <summary>Number of input telemetry records.</summary>
    private const int RowCount = 4096;

    /// <summary>Number of writer fields, including the selected identifier.</summary>
    private const int FieldCount = 16;

    /// <summary>Reader schema projecting only the identifier.</summary>
    private const string ReaderSchema = """
        {"type":"record","name":"Telemetry","fields":[{"name":"id","type":"long"}]}
        """;

    /// <summary>Container shared by both decoding paths.</summary>
    private byte[] _file = [];

    /// <summary>Produces independently repeatable wide telemetry records.</summary>
    /// <returns>Physical writer records.</returns>
    public static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Records()
    {
        await Task.CompletedTask.ConfigureAwait(false);
        for (var index = 0; index < RowCount; index++)
        {
            var row = new Dictionary<string, object?> { ["id"] = (long)index };
            for (var field = 1; field < FieldCount; field++)
            {
                row[$"sensor{field}"] = $"telemetry-sensor-{field}-nominal";
            }

            yield return row;
        }
    }

    /// <summary>Encodes wide records once and verifies both physical and projected identifiers.</summary>
    /// <returns>Setup completion.</returns>
    /// <exception cref="InvalidOperationException">Resolution changes record counts, widths or identifiers.</exception>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        var schema = new StringBuilder("{\"type\":\"record\",\"name\":\"Telemetry\",\"fields\":[{\"name\":\"id\",\"type\":\"long\"}");
        for (var field = 1; field < FieldCount; field++)
        {
            _ = schema.Append($",{{\"name\":\"sensor{field}\",\"type\":\"string\"}}");
        }

        _ = schema.Append("]}");
        await using var stream = new MemoryStream();
        await AvroFile.WriteAsync(stream, schema.ToString(), Records(), AvroCodec.None, CancellationToken.None);
        _file = stream.ToArray();
        var physical = await Physical();
        var projected = await Projected();
        if (physical.Length != RowCount || projected.Length != RowCount)
        {
            throw new InvalidOperationException("Unexpected Avro resolution record count.");
        }

        for (var index = 0; index < RowCount; index++)
        {
            if (physical[index].Count != FieldCount || projected[index].Count != 1
                || !Equals(physical[index]["id"], (long)index) || !Equals(projected[index]["id"], (long)index))
            {
                throw new InvalidOperationException("Unexpected Avro resolution projection.");
            }
        }
    }

    /// <summary>Materializes every writer field through ordinary physical decoding.</summary>
    /// <returns>Wide decoded records.</returns>
    [Benchmark(Baseline = true)]
    public async Task<IReadOnlyDictionary<string, object?>[]> Physical()
    {
        await using var stream = new MemoryStream(_file, writable: false);
        return await AvroFile.ReadAsync(stream, CancellationToken.None).ToArrayAsync();
    }

    /// <summary>Materializes only the identifier through reader-schema resolution.</summary>
    /// <returns>Projected decoded records.</returns>
    [Benchmark]
    public async Task<IReadOnlyDictionary<string, object?>[]> Projected()
    {
        await using var stream = new MemoryStream(_file, writable: false);
        return await AvroFile.ReadResolvedAsync(stream, ReaderSchema, CancellationToken.None).ToArrayAsync();
    }
}
