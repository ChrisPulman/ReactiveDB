// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares projection and relation expansion of identical literal lists.</summary>
[System.Diagnostics.DebuggerDisplay("List relation expansion")]
[MemoryDiagnoser]
public class ListRelationBenchmarks
{
    /// <summary>Number of literal values and expected output rows.</summary>
    private const int ItemCount = 128;

    /// <summary>Expected sum of the values and their one-based positions.</summary>
    private const long ExpectedChecksum = (long)ItemCount * (ItemCount + 1);

    /// <summary>Database shared by both query shapes.</summary>
    private readonly Database _database = new();

    /// <summary>Projection expansion query.</summary>
    private string _projectionSql = string.Empty;

    /// <summary>Relation expansion query.</summary>
    private string _relationSql = string.Empty;

    /// <summary>Builds identical literal inputs and validates both result shapes.</summary>
    /// <returns>Setup completion.</returns>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        var values = new string[ItemCount];
        for (var index = 0; index < values.Length; index++)
        {
            values[index] = (index + 1).ToString(CultureInfo.InvariantCulture);
        }

        var list = $"[{string.Join(',', values)}]";
        _projectionSql = $"SELECT unnest({list}) AS v, generate_subscripts({list},1) AS n";
        _relationSql = $"SELECT * FROM unnest({list}) WITH ORDINALITY AS t(v,n)";
        await ValidateAsync(_projectionSql).ConfigureAwait(false);
        await ValidateAsync(_relationSql).ConfigureAwait(false);
    }

    /// <summary>Expands list values and positions in the projection.</summary>
    /// <returns>Materialized output rows.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> Projection() =>
        _database.Current.QuerySql(_projectionSql, CancellationToken.None).ToArrayAsync();

    /// <summary>Expands a list relation with ordinality.</summary>
    /// <returns>Materialized output rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> Relation() =>
        _database.Current.QuerySql(_relationSql, CancellationToken.None).ToArrayAsync();

    /// <summary>Checks row count and the combined value and position checksum.</summary>
    /// <param name="sql">Query to validate.</param>
    /// <returns>Validation completion.</returns>
    /// <exception cref="InvalidOperationException">Unexpected rows or checksum.</exception>
    private async Task ValidateAsync(string sql)
    {
        var rows = await _database.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync().ConfigureAwait(false);
        long checksum = 0;
        foreach (var row in rows)
        {
            checksum += Convert.ToInt64(row["v"], CultureInfo.InvariantCulture);
            checksum += Convert.ToInt64(row["n"], CultureInfo.InvariantCulture);
        }

        if (rows.Length != ItemCount || checksum != ExpectedChecksum)
        {
            throw new InvalidOperationException("List expansion returned an unexpected row count or checksum.");
        }
    }
}
