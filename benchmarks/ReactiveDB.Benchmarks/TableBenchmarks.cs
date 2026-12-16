// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures bulk insertion and scanning of a table.</summary>
[MemoryDiagnoser]
[DebuggerDisplay("Rows = {_rows.Length}")]
public class TableBenchmarks
{
    /// <summary>Unique keys and values to insert.</summary>
    private readonly int[] _rows = new int[1_000];

    /// <summary>The snapshot used by the scan case.</summary>
    private Table<int, int> _populatedTable = null!;

    /// <summary>Populates the input and table outside measured operations.</summary>
    /// <returns>A task representing setup.</returns>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        for (var index = 0; index < _rows.Length; index++)
        {
            _rows[index] = index;
        }

        _populatedTable = new(static row => row);
        await _populatedTable.InsertAsync(_rows).ConfigureAwait(false);
    }

    /// <summary>Creates a table and inserts all rows in one batch.</summary>
    /// <returns>The committed version.</returns>
    [Benchmark]
    public async Task<long> TableBulkInsert()
    {
        var table = new Table<int, int>(static row => row);
        return await table.InsertAsync(_rows).ConfigureAwait(false);
    }

    /// <summary>Scans a previously populated table.</summary>
    /// <returns>The sum of all rows.</returns>
    [Benchmark]
    public async Task<long> TableScan()
    {
        long sum = 0;
        await foreach (var row in _populatedTable.ReadAsync().ConfigureAwait(false))
        {
            sum += row;
        }

        return sum;
    }
}
