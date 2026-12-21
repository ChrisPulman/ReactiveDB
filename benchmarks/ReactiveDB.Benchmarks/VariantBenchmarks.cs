// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares aggregates over typed telemetry and equivalent VARIANT payloads.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Typed and VARIANT telemetry aggregates")]
public class VariantBenchmarks
{
    /// <summary>Expected sample count.</summary>
    private const long SampleCount = 1024;

    /// <summary>Expected temperature total.</summary>
    private const long TemperatureTotal = 49_776;

    /// <summary>Expected humidity total.</summary>
    private const long HumidityTotal = 34_756;

    /// <summary>Sample count column name.</summary>
    private const string SamplesColumn = "samples";

    /// <summary>Temperature total column name.</summary>
    private const string TemperatureColumn = "temperature";

    /// <summary>Humidity total column name.</summary>
    private const string HumidityColumn = "humidity";

    /// <summary>Aggregate over typed readings.</summary>
    private const string TypedQuery = "SELECT COUNT(*) AS samples, SUM(temperature) AS temperature, SUM(humidity) AS humidity FROM typed_telemetry";

    /// <summary>Aggregate over the same readings extracted from payloads.</summary>
    private const string VariantQuery = "SELECT COUNT(*) AS samples, SUM(temperature) AS temperature, SUM(humidity) AS humidity FROM "
        + "(SELECT CAST(VARIANT_EXTRACT(payload, 'temperature') AS INTEGER) AS temperature, CAST(VARIANT_EXTRACT(payload, 'humidity') AS INTEGER) AS humidity FROM variant_telemetry) t";

    /// <summary>Database containing the two representations of the fixture.</summary>
    private Database _database = null!;

    /// <summary>Creates identical readings and checks the complete aggregate output.</summary>
    /// <returns>Setup completion.</returns>
    /// <exception cref="InvalidOperationException">The aggregate results differ or the fixture is incomplete.</exception>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        _database = new();
        _ = await _database.ExecuteSqlAsync("CREATE TABLE typed_telemetry (temperature INTEGER, humidity INTEGER)", CancellationToken.None);
        _ = await _database.ExecuteSqlAsync("INSERT INTO typed_telemetry SELECT i % 100, i % 70 FROM range(1024) r(i)", CancellationToken.None);
        _ = await _database.ExecuteSqlAsync("CREATE TABLE variant_telemetry (payload VARIANT)", CancellationToken.None);
        _ = await _database.ExecuteSqlAsync(
            "INSERT INTO variant_telemetry SELECT CAST(struct_pack(temperature := temperature, humidity := humidity) AS VARIANT) FROM typed_telemetry",
            CancellationToken.None);

        var typed = await TypedAsync();
        var variant = await VariantAsync();
        if (typed.Length != 1 || variant.Length != 1
            || Convert.ToInt64(typed[0][SamplesColumn], CultureInfo.InvariantCulture) != SampleCount
            || Convert.ToInt64(typed[0][TemperatureColumn], CultureInfo.InvariantCulture) != TemperatureTotal
            || Convert.ToInt64(typed[0][HumidityColumn], CultureInfo.InvariantCulture) != HumidityTotal
            || !Equals(typed[0][SamplesColumn], variant[0][SamplesColumn])
            || !Equals(typed[0][TemperatureColumn], variant[0][TemperatureColumn])
            || !Equals(typed[0][HumidityColumn], variant[0][HumidityColumn]))
        {
            throw new InvalidOperationException("Typed and VARIANT telemetry aggregates differ.");
        }
    }

    /// <summary>Aggregates typed telemetry columns.</summary>
    /// <returns>Materialized aggregate row.</returns>
    [Benchmark(Baseline = true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> TypedAsync() =>
        _database.Current.QuerySql(TypedQuery, CancellationToken.None).ToArrayAsync();

    /// <summary>Extracts and aggregates the corresponding VARIANT fields.</summary>
    /// <returns>Materialized aggregate row.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> VariantAsync() =>
        _database.Current.QuerySql(VariantQuery, CancellationToken.None).ToArrayAsync();
}
