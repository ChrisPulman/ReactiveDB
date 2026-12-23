// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares CSV sampling and declared schemas using the same custom dialect and aggregate.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Rooted CSV dialect inference")]
public class FileDialectBenchmarks
{
    /// <summary>Number of telemetry records in the shared fixture.</summary>
    private const int RowCount = 8192;

    /// <summary>Shared aggregate projection.</summary>
    private const string Projection = "SELECT COUNT(*) AS count, SUM(reading) AS total FROM ";

    /// <summary>Shared explicit semicolon delimiter and double-quote dialect.</summary>
    private const string Reader = "read_csv('telemetry.csv', delim=';', quote='\"', header=true";

    /// <summary>Isolated fixture directory.</summary>
    private string _root = null!;

    /// <summary>Database granting access to the fixture.</summary>
    private Database _database = null!;

    /// <summary>Creates the telemetry file before measurements.</summary>
    /// <returns>Setup completion.</returns>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        _root = Path.Combine(Path.GetTempPath(), $"reactivedb-dialect-{Guid.NewGuid():N}");
        _ = Directory.CreateDirectory(_root);
        _database = new() { FileTransferRoot = _root };
        await using var writer = new StreamWriter(Path.Combine(_root, "telemetry.csv"));
        await writer.WriteLineAsync("sensor;reading");
        for (var index = 0; index < RowCount; index++)
        {
            await writer.WriteLineAsync(string.Create(CultureInfo.InvariantCulture, $"\"sensor;{index}\";{index}"));
        }
    }

    /// <summary>Deletes the isolated telemetry fixture.</summary>
    [GlobalCleanup]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Cleanup() => Directory.Delete(_root, recursive: true);

    /// <summary>Aggregates CSV with the default sampling budget.</summary>
    /// <returns>Materialized aggregate.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> DefaultSample() =>
        _database.QueryFilesSqlAsync($"{Projection}{Reader})", CancellationToken.None).ToArrayAsync();

    /// <summary>Aggregates CSV with full-file inference.</summary>
    /// <returns>Materialized aggregate.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> FullSample() =>
        _database.QueryFilesSqlAsync($"{Projection}{Reader}, sample_size=-1)", CancellationToken.None).ToArrayAsync();

    /// <summary>Aggregates CSV with explicitly declared column types.</summary>
    /// <returns>Materialized aggregate.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> DeclaredColumns() =>
        _database.QueryFilesSqlAsync($"{Projection}{Reader}, columns={{'sensor':'VARCHAR','reading':'BIGINT'}})", CancellationToken.None).ToArrayAsync();
}
