// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures SQL bitwise operations while retaining typed packed results.</summary>
[MemoryDiagnoser]
[DebuggerDisplay("Length = {Length}")]
public class BitwisePackedBenchmarks
{
    /// <summary>The number of aggregate inputs.</summary>
    private const int RowCount = 1_024;

    /// <summary>The reusable database.</summary>
    private readonly Database _database = new();

    /// <summary>Gets or sets a representative non-byte-aligned bit length.</summary>
    [Params(65, 4_099, 65_539)]
    public int Length { get; set; }

    /// <summary>Creates SQL fixtures outside measured operations.</summary>
    /// <returns>Completion of table creation and data loading.</returns>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        _ = await _database.ExecuteSqlAsync("CREATE TABLE masks (id BIGINT PRIMARY KEY, mask BIT)", CancellationToken.None).ConfigureAwait(false);
        _ = await _database.ExecuteSqlAsync(
            $"INSERT INTO masks SELECT i, CASE WHEN i % 2 = 0 THEN ~BITSTRING('0', {Length}) ELSE BITSTRING('1', {Length}) END FROM range({RowCount}) r(i)",
            CancellationToken.None).ConfigureAwait(false);
    }

    /// <summary>Aggregates packed inputs with conjunction.</summary>
    /// <returns>The typed packed result.</returns>
    [Benchmark]
    public async Task<BitString> PackedAnd()
    {
        var row = await _database.Current.QuerySql("SELECT BIT_AND(mask) AS v FROM masks", CancellationToken.None).SingleAsync().ConfigureAwait(false);
        return (BitString)row["v"]!;
    }

    /// <summary>Aggregates packed inputs with exclusive-or.</summary>
    /// <returns>The typed packed result.</returns>
    [Benchmark]
    public async Task<BitString> PackedXor()
    {
        var row = await _database.Current.QuerySql("SELECT BIT_XOR(mask) AS v FROM masks", CancellationToken.None).SingleAsync().ConfigureAwait(false);
        return (BitString)row["v"]!;
    }

    /// <summary>Shifts a packed scalar across byte boundaries.</summary>
    /// <returns>The typed packed result.</returns>
    [Benchmark]
    public async Task<BitString> PackedShift()
    {
        var row = await _database.Current.QuerySql("SELECT mask << 3 AS v FROM masks WHERE id = 0", CancellationToken.None).SingleAsync().ConfigureAwait(false);
        return (BitString)row["v"]!;
    }

    /// <summary>Measures integer aggregation over the same input count.</summary>
    /// <returns>The integer result.</returns>
    [Benchmark]
    public async Task<object?> IntegerXor()
    {
        var row = await _database.Current.QuerySql("SELECT BIT_XOR(id) AS v FROM masks", CancellationToken.None).SingleAsync().ConfigureAwait(false);
        return row["v"];
    }
}
