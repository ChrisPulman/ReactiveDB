// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures rolling telemetry sums with per-row integer frame distances.</summary>
[MemoryDiagnoser]
public class WindowDistanceBenchmarks
{
    /// <summary>Number of consecutive, unique telemetry ticks.</summary>
    private const int RecordCount = 4096;

    /// <summary>Maximum preceding distance and the constant baseline distance.</summary>
    private const int MaximumDistance = 31;

    /// <summary>Read-only catalog used for generated telemetry.</summary>
    private static readonly DatabaseSnapshot Snapshot = new Database().Current;

    /// <summary>Generated integer keys, varying distances and deterministic readings.</summary>
    private static readonly string Source = $" FROM (SELECT CAST(i AS INTEGER) AS tick, CAST(i % {MaximumDistance + 1} AS INTEGER) AS span, "
        + $"i AS reading FROM range({RecordCount}) t(i)) telemetry ORDER BY tick";

    /// <summary>Checks every variable frame against its independently calculated rolling sum.</summary>
    /// <returns>Setup completion.</returns>
    /// <exception cref="InvalidOperationException">A frame returns incorrect telemetry sums.</exception>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        foreach (var unit in new[] { "ROWS", "GROUPS", "RANGE" })
        {
            var rows = await ExecuteAsync(unit, "span").ConfigureAwait(false);
            Validate(rows, variable: true);
        }

        Validate(await ConstantRows().ConfigureAwait(false), variable: false);
    }

    /// <summary>Materializes rolling sums with a constant physical distance.</summary>
    /// <returns>All rolling sums.</returns>
    [Benchmark(Baseline = true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> ConstantRows() => ExecuteAsync("ROWS", MaximumDistance.ToString(System.Globalization.CultureInfo.InvariantCulture));

    /// <summary>Materializes rolling sums with a varying physical distance.</summary>
    /// <returns>All rolling sums.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> VariableRows() => ExecuteAsync("ROWS", "span");

    /// <summary>Materializes rolling sums with a varying peer-group distance.</summary>
    /// <returns>All rolling sums.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> VariableGroups() => ExecuteAsync("GROUPS", "span");

    /// <summary>Materializes rolling sums with a varying integer key distance.</summary>
    /// <returns>All rolling sums.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> VariableRange() => ExecuteAsync("RANGE", "span");

    /// <summary>Executes a telemetry frame query.</summary>
    /// <param name="unit">Frame unit.</param>
    /// <param name="distance">Preceding distance expression.</param>
    /// <returns>Materialized telemetry sums in tick order.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static ValueTask<IReadOnlyDictionary<string, object?>[]> ExecuteAsync(string unit, string distance) =>
        Snapshot.QuerySql($"SELECT SUM(reading) OVER (ORDER BY tick {unit} BETWEEN {distance} PRECEDING AND CURRENT ROW) AS total" + Source, CancellationToken.None).ToArrayAsync();

    /// <summary>Checks each sum using the arithmetic-series formula.</summary>
    /// <param name="rows">Materialized sums.</param>
    /// <param name="variable">Whether distances vary by tick.</param>
    /// <exception cref="InvalidOperationException">The output count or a sum is incorrect.</exception>
    private static void Validate(IReadOnlyDictionary<string, object?>[] rows, bool variable)
    {
        if (rows.Length != RecordCount)
        {
            throw new InvalidOperationException("Unexpected telemetry result count.");
        }

        const int divisor = 2;
        for (var tick = 0; tick < rows.Length; tick++)
        {
            var distance = variable ? tick % (MaximumDistance + 1) : MaximumDistance;
            var first = Math.Max(0, tick - distance);
            var expected = ((long)first + tick) * (tick - first + 1) / divisor;
            if (Convert.ToInt64(rows[tick]["total"], System.Globalization.CultureInfo.InvariantCulture) != expected)
            {
                throw new InvalidOperationException("Unexpected rolling telemetry sum.");
            }
        }
    }
}
