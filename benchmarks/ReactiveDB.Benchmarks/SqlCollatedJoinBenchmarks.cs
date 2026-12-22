// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares hash and general predicate joins over identical collated derived inputs.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Collated equality and predicate joins")]
public class SqlCollatedJoinBenchmarks
{
    /// <summary>Number of rows in each input.</summary>
    private const int RowCount = 512;

    /// <summary>Number of repeated sensor name groups.</summary>
    private const int SensorCount = 32;

    /// <summary>Expected many-to-many matches across repeated sensor names.</summary>
    private const int ExpectedCount = RowCount * RowCount / SensorCount;

    /// <summary>Shared collated derived inputs, including composed and decomposed accents.</summary>
    private const string Inputs = "SELECT l.id AS left_id, r.id AS right_id FROM (SELECT id, name COLLATE nocase.noaccent AS name FROM left_sensors) l "
        + "JOIN (SELECT id, name COLLATE nocase.noaccent AS name FROM right_sensors) r ON l.name = r.name";

    /// <summary>Compound predicate that retains every match while forcing the general join path.</summary>
    private const string GeneralQuery = $"{Inputs} AND r.id >= 0";

    /// <summary>Database shared by both strategies.</summary>
    private readonly Database _database = new();

    /// <summary>Creates inputs and verifies equivalent cardinalities outside the timed region.</summary>
    /// <returns>The setup task.</returns>
    /// <exception cref="InvalidOperationException">The two join paths returned unexpected counts.</exception>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        var token = CancellationToken.None;
        _ = await _database.ExecuteSqlAsync("CREATE TABLE left_sensors (id BIGINT, name VARCHAR)", token).ConfigureAwait(false);
        _ = await _database.ExecuteSqlAsync("CREATE TABLE right_sensors (id BIGINT, name VARCHAR)", token).ConfigureAwait(false);
        for (var index = 0; index < RowCount; index++)
        {
            var sensor = index % SensorCount;
            _ = await _database.ExecuteSqlAsync($"INSERT INTO left_sensors VALUES ({index}, 'SÉNSOR-{sensor}')", token).ConfigureAwait(false);
            _ = await _database.ExecuteSqlAsync($"INSERT INTO right_sensors VALUES ({index}, 'sénsor-{sensor}')", token).ConfigureAwait(false);
        }

        var hash = await HashJoin().ConfigureAwait(false);
        var general = await GeneralPredicateJoin().ConfigureAwait(false);
        if (hash.Length != ExpectedCount || general.Length != ExpectedCount)
        {
            throw new InvalidOperationException($"Expected {ExpectedCount} matches. Hash returned {hash.Length} and general returned {general.Length}.");
        }
    }

    /// <summary>Materializes matches through the optimized equality join.</summary>
    /// <returns>The matching rows.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> HashJoin() =>
        _database.Current.QuerySql(Inputs, CancellationToken.None).ToArrayAsync().AsTask();

    /// <summary>Materializes identical matches through general predicate evaluation.</summary>
    /// <returns>The matching rows.</returns>
    [Benchmark(Baseline = true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> GeneralPredicateJoin() =>
        _database.Current.QuerySql(GeneralQuery, CancellationToken.None).ToArrayAsync().AsTask();
}
