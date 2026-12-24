// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using BenchmarkDotNet.Attributes;
using ReactiveDB.Tests;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares a complete index scan against composite constraint seeks, including snapshot open.</summary>
[MemoryDiagnoser]
[DebuggerDisplay("Descending range = {UseRange}")]
public class SqliteConstraintBenchmarks
{
    /// <summary>Selected sensor.</summary>
    private const long Sensor = 10;

    /// <summary>First physical tick for a sensor.</summary>
    private const long LastTick = 9;

    /// <summary>First tick in the bounded range.</summary>
    private const long High = 7;

    /// <summary>Last tick in the bounded range.</summary>
    private const long Low = 3;

    /// <summary>Row identifier for the selected sensor at tick zero.</summary>
    private const long FirstRowId = 101;

    /// <summary>Shared input file, decompressed outside the measurement.</summary>
    private byte[] _bytes = [];

    /// <summary>Gets or sets whether both endpoints include a tick.</summary>
    [Params(false, true)]
    public bool UseRange { get; set; }

    /// <summary>Verifies both result streams before measuring.</summary>
    /// <returns>Setup completion.</returns>
    [GlobalSetup]
    public async Task Setup()
    {
        _bytes = SqliteConstraintFixture.Data();
        _ = await Scan();
        _ = await Seek();
    }

    /// <summary>Filters all physical records to the selected ticks.</summary>
    /// <returns>Matching record count.</returns>
    [Benchmark(Baseline = true)]
    public async Task<int> Scan()
    {
        await using var stream = new MemoryStream(_bytes, false);
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        return await ValidateAsync(snapshot.ReadIndexAsync(SqliteConstraintFixture.IndexName, CancellationToken.None), false);
    }

    /// <summary>Seeks the sensor prefix or an inclusive descending range.</summary>
    /// <returns>Matching record count.</returns>
    [Benchmark]
    public async Task<int> Seek()
    {
        const string name = SqliteConstraintFixture.IndexName;
        await using var stream = new MemoryStream(_bytes, false);
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        var rows = UseRange
            ? snapshot.ReadIndexRangeAsync(name, [Sensor, High], [Sensor, Low], CancellationToken.None)
            : snapshot.SeekIndexAsync(name, [Sensor], CancellationToken.None);
        return await ValidateAsync(rows, true);
    }

    /// <summary>Matches the physical record against the next expected key and locator.</summary>
    /// <param name="sensor">Leading key.</param>
    /// <param name="tick">Trailing key.</param>
    /// <param name="locator">Physical row identifier.</param>
    /// <param name="expected">Next tick in descending order.</param>
    /// <returns>Whether the record is in position.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static bool Matches(long sensor, long tick, long locator, long expected) =>
        sensor == Sensor && tick == expected && locator == FirstRowId + tick;

    /// <summary>Checks exact tick order and row identifiers for every selected record.</summary>
    /// <param name="rows">Physical index records.</param>
    /// <param name="seek">Whether unrelated records must be rejected.</param>
    /// <returns>Matching record count.</returns>
    /// <exception cref="InvalidOperationException">Unexpected index contents.</exception>
    private async Task<int> ValidateAsync(IAsyncEnumerable<IReadOnlyList<object?>> rows, bool seek)
    {
        var (high, low) = UseRange ? (High, Low) : (LastTick, 0L);
        var expected = high;
        await foreach (var row in rows)
        {
            if (row is not [long sensor, long tick, long locator])
            {
                throw new InvalidOperationException("Invalid constraint record.");
            }

            if (!seek && (sensor != Sensor || tick > high || tick < low))
            {
                continue;
            }

            if (!Matches(sensor, tick, locator, expected))
            {
                throw new InvalidOperationException("Unexpected constraint key or locator.");
            }

            expected--;
        }

        if (expected != low - 1)
        {
            throw new InvalidOperationException("Incomplete constraint result.");
        }

        return checked((int)(high - expected));
    }
}
