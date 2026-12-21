// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares local and attached reference-table joins over IoT readings.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("SQL attachment joins")]
public class SqlAttachmentBenchmarks : IAsyncDisposable
{
    /// <summary>Expected number of sensor groups.</summary>
    private const int GroupCount = 16;

    /// <summary>Aggregate using the primary database's reference table.</summary>
    private const string LocalQuery = "SELECT s.zone, COUNT(*) AS samples, SUM(r.reading) AS total FROM iot.readings r JOIN iot.sensors s ON r.sensor_id = s.sensor_id GROUP BY s.zone ORDER BY s.zone";

    /// <summary>Equivalent aggregate using the attached database's reference table.</summary>
    private const string AttachedQuery = "SELECT s.zone, COUNT(*) AS samples, SUM(r.reading) AS total FROM iot.readings r"
        + " JOIN reference.iot.sensors s ON r.sensor_id = s.sensor_id GROUP BY s.zone ORDER BY s.zone";

    /// <summary>Primary database holding readings and the local reference table.</summary>
    private readonly Database _primary = new();

    /// <summary>Borrowed database holding an identical reference table.</summary>
    private readonly Database _reference = new();

    /// <summary>Connection used by both measured queries.</summary>
    private DatabaseConnection _connection = null!;

    /// <summary>Creates the data and validates equivalent aggregate results.</summary>
    /// <returns>Setup completion.</returns>
    /// <exception cref="InvalidOperationException">The aggregate results differ or have an unexpected count.</exception>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        _ = await _primary.ExecuteSqlAsync("CREATE SCHEMA iot", CancellationToken.None).ConfigureAwait(false);
        _ = await _reference.ExecuteSqlAsync("CREATE SCHEMA iot", CancellationToken.None).ConfigureAwait(false);
        _ = await _primary.ExecuteSqlAsync("CREATE TABLE iot.readings (sensor_id INTEGER, reading INTEGER)", CancellationToken.None).ConfigureAwait(false);
        _ = await _primary.ExecuteSqlAsync("INSERT INTO iot.readings SELECT CAST(i % 64 AS INTEGER), CAST(i % 100 AS INTEGER) FROM range(4096) r(i)", CancellationToken.None).ConfigureAwait(false);
        await PopulateSensorsAsync(_primary).ConfigureAwait(false);
        await PopulateSensorsAsync(_reference).ConfigureAwait(false);
        _connection = new(_primary);
        await _connection.AttachAsync("reference", _reference, true, CancellationToken.None).ConfigureAwait(false);

        var local = await LocalAsync().ConfigureAwait(false);
        var attached = await AttachedAsync().ConfigureAwait(false);
        if (local.Length != GroupCount || attached.Length != local.Length)
        {
            throw new InvalidOperationException("Unexpected attachment benchmark group count.");
        }

        for (var index = 0; index < local.Length; index++)
        {
            foreach (var (name, value) in local[index])
            {
                if (!attached[index].TryGetValue(name, out var other) || !Equals(value, other))
                {
                    throw new InvalidOperationException("Local and attached aggregate results differ.");
                }
            }
        }
    }

    /// <summary>Measures the join against the primary database's reference table.</summary>
    /// <returns>Materialized aggregate rows.</returns>
    [Benchmark(Baseline = true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> LocalAsync() =>
        _connection.QuerySql(LocalQuery, CancellationToken.None).ToArrayAsync();

    /// <summary>Measures the join against the borrowed attached database.</summary>
    /// <returns>Materialized aggregate rows.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> AttachedAsync() =>
        _connection.QuerySql(AttachedQuery, CancellationToken.None).ToArrayAsync();

    /// <summary>Disposes connection-owned state after measurement.</summary>
    /// <returns>Cleanup completion.</returns>
    [GlobalCleanup]
    public async ValueTask DisposeAsync()
    {
        await _connection.DisposeAsync().ConfigureAwait(false);
        GC.SuppressFinalize(this);
    }

    /// <summary>Populates one copy of the sensor reference table.</summary>
    /// <param name="database">Database receiving the reference table.</param>
    /// <returns>Population completion.</returns>
    private static async Task PopulateSensorsAsync(Database database)
    {
        _ = await database.ExecuteSqlAsync("CREATE TABLE iot.sensors (sensor_id INTEGER, zone INTEGER)", CancellationToken.None).ConfigureAwait(false);
        _ = await database.ExecuteSqlAsync("INSERT INTO iot.sensors SELECT CAST(i AS INTEGER), CAST(i % 16 AS INTEGER) FROM range(64) r(i)", CancellationToken.None).ConfigureAwait(false);
    }
}
