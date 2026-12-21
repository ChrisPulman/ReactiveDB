// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures repeated timezone parsing within and beyond the CLR year range.</summary>
[MemoryDiagnoser]
[DebuggerDisplay("Timestamp year = {Year}")]
public class ExtendedZoneBenchmarks
{
    /// <summary>Number of timestamps per operation.</summary>
    private const int RowCount = 1024;

    /// <summary>Alternation interval for fixture timestamps.</summary>
    private const int Period = 2;

    /// <summary>Prepared numeric-offset query.</summary>
    private IAsyncEnumerable<IReadOnlyDictionary<string, object?>> _numeric = null!;

    /// <summary>Prepared named-zone query.</summary>
    private IAsyncEnumerable<IReadOnlyDictionary<string, object?>> _named = null!;

    /// <summary>Gets or sets the input year.</summary>
    [Params(2024, 12_000)]
    public int Year { get; set; }

    /// <summary>Binds the repeated layouts and validates all parsed instants.</summary>
    /// <returns>Setup completion.</returns>
    /// <exception cref="InvalidOperationException">A parsed result differs from the expected instant.</exception>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        var snapshot = new Database().Current;
        var year = Year.ToString(CultureInfo.InvariantCulture);
        _numeric = snapshot.QuerySql(Query(year, "+00:00", "%z"), CancellationToken.None);
        _named = snapshot.QuerySql(Query(year, "UTC", "%Z"), CancellationToken.None);
        var expected = await snapshot.QuerySql(
            $"SELECT TIMESTAMPTZ '{year}-01-02 03:04:05+00' AS first, TIMESTAMPTZ '{year}-01-02 04:04:05+00' AS second",
            CancellationToken.None).SingleAsync();
        Verify(await Numeric(), expected);
        Verify(await NamedUtc(), expected);
    }

    /// <summary>Materializes timestamps parsed with a numeric UTC offset.</summary>
    /// <returns>Parsed rows.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> Numeric() => _numeric.ToArrayAsync();

    /// <summary>Materializes timestamps parsed with the named UTC zone.</summary>
    /// <returns>Parsed rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> NamedUtc() => _named.ToArrayAsync();

    /// <summary>Constructs a query with alternating values and a single repeated format.</summary>
    /// <param name="year">Calendar year.</param>
    /// <param name="zone">Input zone.</param>
    /// <param name="directive">Format directive for the zone.</param>
    /// <returns>SQL query.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static string Query(string year, string zone, string directive) =>
        $"SELECT strptime(CASE WHEN i % 2 = 0 THEN '{year}-01-02 03:04:05 {zone}' ELSE '{year}-01-02 04:04:05 {zone}' END, "
        + $"'%Y-%m-%d %H:%M:%S {directive}') AS v FROM range(1024) t(i)";

    /// <summary>Compares every result with the corresponding UTC literal.</summary>
    /// <param name="rows">Materialized parsed rows.</param>
    /// <param name="expected">Expected UTC instants.</param>
    /// <exception cref="InvalidOperationException">The row count or an instant differs.</exception>
    private static void Verify(IReadOnlyDictionary<string, object?>[] rows, IReadOnlyDictionary<string, object?> expected)
    {
        if (rows.Length != RowCount)
        {
            throw new InvalidOperationException("Unexpected timezone parsing row count.");
        }

        for (var index = 0; index < rows.Length; index++)
        {
            var value = expected[index % Period == 0 ? "first" : "second"];
            if (value is null || !Equals(rows[index]["v"], value))
            {
                throw new InvalidOperationException("Timezone parsing returned an unexpected instant.");
            }
        }
    }
}
