// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares direct and reusable parameterized forms of a sensor reading query.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Prepared sensor readings")]
public class SqlPreparedReadingBenchmarks
{
    /// <summary>Parameterized query shared by the C# and SQL prepared paths.</summary>
    private const string ParameterizedQuery = "WITH sensor AS (SELECT reading FROM readings WHERE sensor_id = $1) "
        + "SELECT reading AS value FROM sensor WHERE reading >= $2 ORDER BY reading";

    /// <summary>Equivalent query with the measured input values embedded in SQL.</summary>
    private const string DirectQuery = "WITH sensor AS (SELECT reading FROM readings WHERE sensor_id = 2) "
        + "SELECT reading AS value FROM sensor WHERE reading >= 20 ORDER BY reading";

    /// <summary>Selected sensor identifier.</summary>
    private const int SensorId = 2;

    /// <summary>Inclusive reading threshold and first expected result.</summary>
    private const int Threshold = 20;

    /// <summary>Second expected result.</summary>
    private const int SecondReading = 25;

    /// <summary>Expected number of selected readings.</summary>
    private const int ExpectedCount = 2;

    /// <summary>Reusable C# parameter template.</summary>
    private static readonly SqlParameterTemplate Template = SqlParameters.Prepare(ParameterizedQuery);

    /// <summary>Database and session shared by all three measurements.</summary>
    private readonly Database _database = new();

    /// <summary>Creates sensor readings and checks all three forms before measuring.</summary>
    /// <returns>Setup completion.</returns>
    /// <exception cref="InvalidOperationException">A query returns unexpected readings.</exception>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        _ = await _database.ExecuteSqlAsync("CREATE TABLE readings (sensor_id INTEGER, reading INTEGER)", CancellationToken.None);
        _ = await _database.ExecuteSqlAsync("INSERT INTO readings VALUES (1, 12), (2, 19), (2, 25), (2, 20), (3, 88)", CancellationToken.None);
        _ = await _database.ExecuteSqlAsync($"PREPARE reading_query AS {ParameterizedQuery}", CancellationToken.None);
        Check(await Direct());
        Check(await TemplateQuery());
        Check(await PreparedQuery());
    }

    /// <summary>Parses and executes the direct SQL query.</summary>
    /// <returns>Materialized reading rows.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> Direct() =>
        _database.Current.QuerySql(DirectQuery, CancellationToken.None).ToArrayAsync().AsTask();

    /// <summary>Binds values to the reusable C# template and executes it.</summary>
    /// <returns>Materialized reading rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> TemplateQuery() =>
        Template.Bind(SensorId, Threshold).Query(_database.Current, CancellationToken.None).ToArrayAsync().AsTask();

    /// <summary>Executes the SQL PREPARE statement registered during setup.</summary>
    /// <returns>Materialized reading rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> PreparedQuery() =>
        _database.Current.QuerySql("EXECUTE reading_query(2, 20)", CancellationToken.None).ToArrayAsync().AsTask();

    /// <summary>Checks the exact ordered values and single-column result shape.</summary>
    /// <param name="rows">Materialized result.</param>
    /// <exception cref="InvalidOperationException">The result differs from the fixture expectation.</exception>
    private static void Check(IReadOnlyDictionary<string, object?>[] rows)
    {
        if (rows.Length != ExpectedCount || rows[0].Count != 1 || rows[1].Count != 1
            || !Equals(rows[0].GetValueOrDefault("value"), Threshold) || !Equals(rows[1].GetValueOrDefault("value"), SecondReading))
        {
            throw new InvalidOperationException("Prepared sensor query returned unexpected readings.");
        }
    }
}
