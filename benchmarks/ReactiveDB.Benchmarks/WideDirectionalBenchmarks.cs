// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures directional rounding of integers beyond double precision.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Wide integer directional rounding")]
public class WideDirectionalBenchmarks
{
    /// <summary>Number of input rows.</summary>
    private const int RowCount = 1024;

    /// <summary>First input magnitude, one above the exact double integer range.</summary>
    private const long BaseValue = 9_007_199_254_740_993L;

    /// <summary>Projection measured and verified by this benchmark.</summary>
    private const string Query = "SELECT id, CEIL(value) AS c, FLOOR(value) AS f, EVEN(value) AS e FROM wide_values";

    /// <summary>Database containing the benchmark inputs.</summary>
    private Database _database = null!;

    /// <summary>Creates the inputs and verifies each result before timing.</summary>
    /// <returns>Setup completion.</returns>
    /// <exception cref="InvalidOperationException">A result does not match the exact integer reference.</exception>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        const int halves = 2;
        const int midpoint = RowCount / halves;
        _database = new();
        _ = await _database.ExecuteSqlAsync("CREATE TABLE wide_values (id BIGINT, value BIGINT)", CancellationToken.None);
        _ = await _database.ExecuteSqlAsync(
            $"INSERT INTO wide_values SELECT i, CASE WHEN i < {midpoint} THEN CAST('9007199254740993' AS BIGINT) + i ELSE -(CAST('9007199254740993' AS BIGINT) + i) END FROM range({RowCount}) r(i)",
            CancellationToken.None);

        var rows = await ReadAsync();
        if (rows.Length != RowCount)
        {
            throw new InvalidOperationException("Unexpected wide directional rounding row count.");
        }

        foreach (var row in rows)
        {
            var id = Convert.ToInt64(row["id"], System.Globalization.CultureInfo.InvariantCulture);
            var input = id < midpoint ? BaseValue + id : -BaseValue - id;
            var even = long.IsEvenInteger(input) ? input : input + (input > 0 ? 1 : -1);
            if (!Equals(row["c"], input) || !Equals(row["f"], input) || !Equals(row["e"], even))
            {
                throw new InvalidOperationException($"Unexpected wide directional rounding result for row {id}.");
            }
        }
    }

    /// <summary>Materializes ceiling, floor, and even projections over wide integers.</summary>
    /// <returns>Number of materialized rows.</returns>
    [Benchmark]
    public async Task<int> WideIntegers() => (await ReadAsync()).Length;

    /// <summary>Executes the shared projection.</summary>
    /// <returns>Materialized result rows.</returns>
    private async Task<IReadOnlyDictionary<string, object?>[]> ReadAsync() =>
        await _database.Current.QuerySql(Query, CancellationToken.None).ToArrayAsync();
}
