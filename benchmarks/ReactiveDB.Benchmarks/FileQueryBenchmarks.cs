// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares explicit CSV lists and glob discovery for grouped telemetry file queries.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Telemetry CSV list versus glob")]
public class FileQueryBenchmarks
{
    /// <summary>Number of telemetry files.</summary>
    private const int FileCount = 4;

    /// <summary>Number of readings in each file.</summary>
    private const int RowsPerFile = 1024;

    /// <summary>Number of telemetry sensors.</summary>
    private const int SensorCount = 16;

    /// <summary>Unique fixture directory.</summary>
    private string _root = null!;

    /// <summary>Database resolving file paths inside the fixture root.</summary>
    private Database _database = null!;

    /// <summary>Creates identical-schema telemetry shards outside measurement.</summary>
    /// <returns>Fixture creation completion.</returns>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        _root = Path.Combine(Path.GetTempPath(), $"reactivedb-file-query-{Guid.NewGuid():N}");
        _ = Directory.CreateDirectory(_root);
        _database = new() { FileTransferRoot = _root };
        for (var file = 0; file < FileCount; file++)
        {
            await using var writer = new StreamWriter(Path.Combine(_root, $"telemetry-{file}.csv"));
            await writer.WriteLineAsync("sensor,reading");
            for (var row = 0; row < RowsPerFile; row++)
            {
                await writer.WriteLineAsync(string.Create(CultureInfo.InvariantCulture, $"{row % SensorCount},{row + file}"));
            }
        }
    }

    /// <summary>Removes the fixture directory after all measurements.</summary>
    [GlobalCleanup]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Cleanup() => Directory.Delete(_root, recursive: true);

    /// <summary>Materializes grouped telemetry from an explicit list of all shards.</summary>
    /// <returns>Grouped telemetry rows.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> ExplicitList() =>
        _database.QueryFilesSqlAsync(
            "SELECT sensor, SUM(reading) AS total FROM read_csv(['telemetry-0.csv','telemetry-1.csv','telemetry-2.csv','telemetry-3.csv']) GROUP BY sensor",
            CancellationToken.None).ToArrayAsync();

    /// <summary>Materializes the same grouped telemetry from glob discovery.</summary>
    /// <returns>Grouped telemetry rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> Glob() =>
        _database.QueryFilesSqlAsync("SELECT sensor, SUM(reading) AS total FROM read_csv('telemetry-*.csv') GROUP BY sensor", CancellationToken.None).ToArrayAsync();
}
