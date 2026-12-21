// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares physical, named, and SQL access to the same SQLite sensor values.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("SQLite named row traversal")]
public class SqliteNamedBenchmarks
{
    /// <summary>The number of records in the fixture.</summary>
    private const int RowCount = 600;

    /// <summary>The sum of sensors 1 through 4 over 150 ticks each.</summary>
    private const long ExpectedTotal = 1_500;

    /// <summary>The position of the sensor in the physical record.</summary>
    private const int SensorIndex = 0;

    /// <summary>The fixture table name.</summary>
    private const string TableName = "events";

    /// <summary>The sensor column name.</summary>
    private const string SensorName = "sensor";

    /// <summary>The SQL projection of the sensor column.</summary>
    private const string SensorQuery = "SELECT sensor FROM sqlite_scan('input','events')";

    /// <summary>The shared, immutable fixture bytes.</summary>
    private readonly byte[] _bytes = Tests.SqliteIndexFixtures.Large();

    /// <summary>Verifies that each path consumes equivalent nonzero sensor values before timing.</summary>
    /// <returns>A task representing the validation.</returns>
    /// <exception cref="InvalidOperationException">The paths return totals that differ from the fixture.</exception>
    [GlobalSetup]
    public async Task Setup()
    {
        var physical = await Physical();
        var named = await Named();
        var sql = await Sql();
        if (physical != ExpectedTotal || physical != named || physical != sql)
        {
            throw new InvalidOperationException($"SQLite sensor totals differ or do not match the fixture: physical={physical}, named={named}, SQL={sql}.");
        }
    }

    /// <summary>Streams physical records and sums the indexed sensor values.</summary>
    /// <returns>The sensor total.</returns>
    [Benchmark(Baseline = true, OperationsPerInvoke = RowCount)]
    public async Task<long> Physical()
    {
        await using var stream = new MemoryStream(_bytes, false);
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        long total = 0;
        await foreach (var row in snapshot.ReadWithoutRowIdAsync(TableName, CancellationToken.None))
        {
            total += (long)row[SensorIndex]!;
        }

        return total;
    }

    /// <summary>Streams named records and sums the sensor values.</summary>
    /// <returns>The sensor total.</returns>
    [Benchmark(OperationsPerInvoke = RowCount)]
    public async Task<long> Named()
    {
        await using var stream = new MemoryStream(_bytes, false);
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        long total = 0;
        await foreach (var row in snapshot.ReadNamedRowsAsync(TableName, CancellationToken.None))
        {
            total += (long)row[SensorName]!;
        }

        return total;
    }

    /// <summary>Streams the SQL projection and sums the sensor values.</summary>
    /// <returns>The sensor total.</returns>
    [Benchmark(OperationsPerInvoke = RowCount)]
    public async Task<long> Sql()
    {
        await using var stream = new MemoryStream(_bytes, false);
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        long total = 0;
        await foreach (var row in snapshot.QuerySqliteAsync(SensorQuery, CancellationToken.None))
        {
            total += (long)row[SensorName]!;
        }

        return total;
    }
}
