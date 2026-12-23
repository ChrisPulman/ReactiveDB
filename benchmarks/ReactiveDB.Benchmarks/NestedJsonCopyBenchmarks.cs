// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Text.Json;
using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares newline-delimited and array JSON COPY output for nested telemetry.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Nested telemetry JSON COPY")]
public class NestedJsonCopyBenchmarks
{
    /// <summary>Number of nested telemetry records exported per invocation.</summary>
    private const int RowCount = 8192;

    /// <summary>Isolated output directory.</summary>
    private string _root = null!;

    /// <summary>Database owning the nested source and granted output root.</summary>
    private Database _database = null!;

    /// <summary>Checks nested output fields against the projected identifier.</summary>
    /// <param name="row">Parsed JSON record.</param>
    /// <exception cref="InvalidOperationException">Nested telemetry fields differ.</exception>
    public static void Verify(JsonElement row)
    {
        var id = row.GetProperty("id").GetInt64();
        var payload = row.GetProperty("payload");
        var readings = payload.GetProperty("readings");
        const int readingCount = 2;
        if (id is < 0 or >= RowCount || payload.GetProperty("sensor").GetString() != "temperature"
            || !payload.GetProperty("active").GetBoolean() || readings.GetArrayLength() != readingCount
            || readings[0].GetInt64() != id || readings[1].GetInt64() != id + 1)
        {
            throw new InvalidOperationException("Unexpected nested telemetry JSON content.");
        }
    }

    /// <summary>Creates nested telemetry and independently verifies each output document.</summary>
    /// <returns>Setup completion.</returns>
    /// <exception cref="InvalidOperationException">COPY counts or JSON content differ.</exception>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        _root = Path.Combine(Path.GetTempPath(), $"reactivedb-nested-json-{Guid.NewGuid():N}");
        _ = Directory.CreateDirectory(_root);
        _database = new() { FileTransferRoot = _root };
        _ = await _database.ExecuteSqlAsync(
            $"CREATE TABLE telemetry AS SELECT i AS id, STRUCT_PACK(sensor := 'temperature', readings := [i, i + 1], active := true) AS payload FROM range({RowCount}) t(i)",
            CancellationToken.None);
        if (await JsonLines() != RowCount || await JsonArray() != RowCount)
        {
            throw new InvalidOperationException("Unexpected JSON COPY row count.");
        }

        var count = 0;
        using var reader = new StreamReader(Path.Combine(_root, "telemetry.jsonl"));
        while (await reader.ReadLineAsync() is { } line)
        {
            using var document = JsonDocument.Parse(line);
            Verify(document.RootElement);
            count++;
        }

        await using var stream = File.OpenRead(Path.Combine(_root, "telemetry.json"));
        using var array = await JsonDocument.ParseAsync(stream);
        foreach (var row in array.RootElement.EnumerateArray())
        {
            Verify(row);
        }

        if (count != RowCount || array.RootElement.GetArrayLength() != RowCount)
        {
            throw new InvalidOperationException("Unexpected JSON output record count.");
        }
    }

    /// <summary>Removes the isolated output files after measurement.</summary>
    [GlobalCleanup]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Cleanup() => Directory.Delete(_root, recursive: true);

    /// <summary>Copies nested records as newline-delimited JSON objects.</summary>
    /// <returns>Exported row count.</returns>
    [Benchmark(Baseline = true)]
    public async Task<long> JsonLines() =>
        await _database.ExecuteSqlAsync("COPY telemetry TO 'telemetry.jsonl' (FORMAT json, OVERWRITE true, ARRAY false)", CancellationToken.None);

    /// <summary>Copies the same nested records as one JSON array.</summary>
    /// <returns>Exported row count.</returns>
    [Benchmark]
    public async Task<long> JsonArray() =>
        await _database.ExecuteSqlAsync("COPY telemetry TO 'telemetry.json' (FORMAT json, OVERWRITE true, ARRAY true)", CancellationToken.None);
}
