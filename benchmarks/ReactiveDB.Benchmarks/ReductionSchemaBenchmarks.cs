// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures declaration capture for reductions over empty typed inputs.</summary>
[MemoryDiagnoser]
[DebuggerDisplay("Empty reduction schemas")]
public class ReductionSchemaBenchmarks
{
    /// <summary>Grouped numeric reductions.</summary>
    private const string GroupedSql = "CREATE TABLE result AS SELECT device, SUM(reading) AS total, AVG(reading) AS average FROM telemetry GROUP BY device";

    /// <summary>Windowed numeric reductions.</summary>
    private const string WindowSql = "CREATE TABLE result AS SELECT SUM(reading) OVER (PARTITION BY device) AS total, "
        + "AVG(reading) OVER (PARTITION BY device) AS average FROM telemetry";

    /// <summary>Window ranking outputs.</summary>
    private const string RankingSql = "CREATE TABLE result AS SELECT ROW_NUMBER() OVER (ORDER BY reading) AS rn, "
        + "RANK() OVER (ORDER BY reading) AS rnk, DENSE_RANK() OVER (ORDER BY reading) AS dense FROM telemetry";

    /// <summary>Column names of the grouped result.</summary>
    private static readonly string[] GroupedColumns = ["device", "total", "average"];

    /// <summary>Column names of the windowed reductions.</summary>
    private static readonly string[] WindowColumns = ["total", "average"];

    /// <summary>Column names of the window ranks.</summary>
    private static readonly string[] RankingColumns = ["rn", "rnk", "dense"];

    /// <summary>Empty typed source shared by measured transactions.</summary>
    private DatabaseSnapshot _source = null!;

    /// <summary>Creates the input and validates empty output counts and declared column shapes.</summary>
    /// <returns>Setup completion.</returns>
    /// <exception cref="InvalidOperationException">A captured schema or result differs.</exception>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE telemetry (device INTEGER, reading BIGINT)", CancellationToken.None);
        _source = database.Current;
        await VerifyAsync(database, GroupedSql, GroupedColumns);
        await VerifyAsync(database, WindowSql, WindowColumns);
        await VerifyAsync(database, RankingSql, RankingColumns);
    }

    /// <summary>Captures grouped SUM and AVG declarations.</summary>
    /// <returns>Materialized row count.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> Grouped() => ExecuteAsync(GroupedSql);

    /// <summary>Captures windowed SUM and AVG declarations.</summary>
    /// <returns>Materialized row count.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> Windowed() => ExecuteAsync(WindowSql);

    /// <summary>Captures window ranking declarations.</summary>
    /// <returns>Materialized row count.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> Ranking() => ExecuteAsync(RankingSql);

    /// <summary>Checks aliases and empty row counts on a published result.</summary>
    /// <param name="database">Fixture database.</param>
    /// <param name="sql">Result creation statement.</param>
    /// <param name="columns">Expected output aliases.</param>
    /// <returns>Validation completion.</returns>
    /// <exception cref="InvalidOperationException">The result shape differs.</exception>
    private static async Task VerifyAsync(Database database, string sql, string[] columns)
    {
        if (await database.ExecuteSqlAsync(sql, CancellationToken.None) != 0)
        {
            throw new InvalidOperationException("Expected an empty result table.");
        }

        var schema = await database.Current.QuerySql("DESCRIBE result", CancellationToken.None).ToArrayAsync();
        var count = await database.Current.QuerySql("SELECT COUNT(*) AS n FROM result", CancellationToken.None).SingleAsync();
        if (schema.Length != columns.Length || Convert.ToInt64(count["n"], CultureInfo.InvariantCulture) != 0)
        {
            throw new InvalidOperationException("Unexpected reduction schema or row count.");
        }

        for (var index = 0; index < columns.Length; index++)
        {
            if (!Equals(schema[index]["column_name"], columns[index]))
            {
                throw new InvalidOperationException("Unexpected reduction column name.");
            }
        }

        _ = await database.ExecuteSqlAsync("DROP TABLE result", CancellationToken.None);
    }

    /// <summary>Creates a result in a fresh transaction without publishing it.</summary>
    /// <param name="sql">Result creation statement.</param>
    /// <returns>Materialized row count.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private ValueTask<long> ExecuteAsync(string sql) => new DatabaseTransaction(_source, false).ExecuteSqlAsync(sql, CancellationToken.None);
}
