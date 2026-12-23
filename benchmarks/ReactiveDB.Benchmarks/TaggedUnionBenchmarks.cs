// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares direct tagged-member extraction with an explicit tag guard.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Tagged union numeric aggregation")]
public class TaggedUnionBenchmarks
{
    /// <summary>Number of mixed tagged input rows.</summary>
    private const int RowCount = 8192;

    /// <summary>Number of even-indexed numeric members.</summary>
    private const int NumericCount = RowCount / 2;

    /// <summary>Database holding the mixed tagged column.</summary>
    private Database _database = null!;

    /// <summary>Creates mixed numeric and text members and verifies both aggregate totals.</summary>
    /// <returns>Setup completion.</returns>
    /// <exception cref="InvalidOperationException">An aggregate returns an unexpected total.</exception>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        _database = new();
        _ = await _database.ExecuteSqlAsync("CREATE TABLE tagged (item UNION(n BIGINT, s VARCHAR))", CancellationToken.None);
        _ = await _database.ExecuteSqlAsync(
            $"INSERT INTO tagged SELECT union_value(n := i) FROM range({RowCount}) t(i) WHERE i % 2 = 0",
            CancellationToken.None);
        _ = await _database.ExecuteSqlAsync(
            $"INSERT INTO tagged SELECT union_value(s := 'sensor') FROM range({RowCount}) t(i) WHERE i % 2 = 1",
            CancellationToken.None);
        const long expected = (long)NumericCount * (NumericCount - 1);
        if (Convert.ToInt64((await Extract())["total"], CultureInfo.InvariantCulture) != expected
            || Convert.ToInt64((await Guarded())["total"], CultureInfo.InvariantCulture) != expected)
        {
            throw new InvalidOperationException("Unexpected tagged numeric total.");
        }
    }

    /// <summary>Aggregates the numeric member directly, ignoring other active tags.</summary>
    /// <returns>Numeric total.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> Extract() =>
        _database.Current.QuerySql("SELECT SUM(UNION_EXTRACT(item, 'n')) AS total FROM tagged", CancellationToken.None).SingleAsync();

    /// <summary>Aggregates the numeric member after an explicit active-tag check.</summary>
    /// <returns>Numeric total.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> Guarded() =>
        _database.Current.QuerySql(
            "SELECT SUM(CASE WHEN UNION_TAG(item) = 'n' THEN UNION_EXTRACT(item, 'n') END) AS total FROM tagged",
            CancellationToken.None).SingleAsync();
}
