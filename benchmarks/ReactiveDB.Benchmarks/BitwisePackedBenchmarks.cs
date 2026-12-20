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

    /// <summary>The packed conjunction query.</summary>
    private string _andSql = string.Empty;

    /// <summary>The packed exclusive-or query.</summary>
    private string _xorSql = string.Empty;

    /// <summary>The scalar shift query.</summary>
    private string _shiftSql = string.Empty;

    /// <summary>Gets or sets a representative non-byte-aligned bit length.</summary>
    [Params(65, 4_099, 65_539)]
    public int Length { get; set; }

    /// <summary>Creates SQL fixtures outside measured operations.</summary>
    [GlobalSetup]
    public void Setup()
    {
        var first = new string('1', Length);
        var second = new string('0', Length - 1) + "1";
        var source = $"FROM range({RowCount}) r(i)";
        var value = $"CAST(CASE WHEN i % 2 = 0 THEN '{first}' ELSE '{second}' END AS BIT)";
        _andSql = $"SELECT BIT_AND({value}) AS v {source}";
        _xorSql = $"SELECT BIT_XOR({value}) AS v {source}";
        _shiftSql = $"SELECT CAST('{first}' AS BIT) << 3 AS v";
    }

    /// <summary>Aggregates packed inputs with conjunction.</summary>
    /// <returns>The typed packed result.</returns>
    [Benchmark]
    public async Task<BitString> PackedAnd()
    {
        var row = await _database.Current.QuerySql(_andSql, CancellationToken.None).SingleAsync().ConfigureAwait(false);
        return (BitString)row["v"]!;
    }

    /// <summary>Aggregates packed inputs with exclusive-or.</summary>
    /// <returns>The typed packed result.</returns>
    [Benchmark]
    public async Task<BitString> PackedXor()
    {
        var row = await _database.Current.QuerySql(_xorSql, CancellationToken.None).SingleAsync().ConfigureAwait(false);
        return (BitString)row["v"]!;
    }

    /// <summary>Shifts a packed scalar across byte boundaries.</summary>
    /// <returns>The typed packed result.</returns>
    [Benchmark]
    public async Task<BitString> PackedShift()
    {
        var row = await _database.Current.QuerySql(_shiftSql, CancellationToken.None).SingleAsync().ConfigureAwait(false);
        return (BitString)row["v"]!;
    }

    /// <summary>Measures integer aggregation over the same input count.</summary>
    /// <returns>The integer result.</returns>
    [Benchmark]
    public async Task<object?> IntegerXor()
    {
        var row = await _database.Current.QuerySql($"SELECT BIT_XOR(i) AS v FROM range({RowCount}) r(i)", CancellationToken.None).SingleAsync().ConfigureAwait(false);
        return row["v"];
    }
}
