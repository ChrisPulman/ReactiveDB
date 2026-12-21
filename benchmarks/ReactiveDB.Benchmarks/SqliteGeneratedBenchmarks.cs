// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares reading stored and virtual SQLite telemetry scaling.</summary>
[MemoryDiagnoser]
[DebuggerDisplay("SQLite generated telemetry")]
public class SqliteGeneratedBenchmarks
{
    /// <summary>Number of prepared telemetry records.</summary>
    private const int RowCount = 1024;

    /// <summary>Scale applied to each raw reading.</summary>
    private const long Scale = 10;

    /// <summary>Offset applied after scaling.</summary>
    private const long Offset = 5;

    /// <summary>Declaration ordinal of the stored column.</summary>
    private const int StoredOrdinal = 2;

    /// <summary>Prepared physical rows reused by both measurements.</summary>
    private SqliteLogicalRow[] _rows = null!;

    /// <summary>Stored generated column metadata.</summary>
    private Func<SqliteLogicalRow, object?> _stored = null!;

    /// <summary>Virtual generated column metadata.</summary>
    private Func<SqliteLogicalRow, object?> _virtual = null!;

    /// <summary>Creates rows and validates both generated columns against every expected value.</summary>
    /// <exception cref="InvalidOperationException">A generated value does not match the fixture.</exception>
    [GlobalSetup]
    public void Setup()
    {
        var table = SqliteTableInfo.Parse("CREATE TABLE telemetry (raw INTEGER, "
            + "scaled_virtual INTEGER GENERATED ALWAYS AS (raw * 10 + 5) VIRTUAL, "
            + "scaled_stored INTEGER GENERATED ALWAYS AS (raw * 10 + 5) STORED)");
        var readers = SqliteGeneratedPlan.Bind(table)!;
        _virtual = readers[1];
        _stored = readers[StoredOrdinal];
        _rows = new SqliteLogicalRow[RowCount];
        for (var index = 0; index < _rows.Length; index++)
        {
            var expected = (index * Scale) + Offset;
            var row = new SqliteLogicalRow(index, [(long)index, expected]);
            if (!Equals(_stored(row), expected) || !Equals(_virtual(row), expected))
            {
                throw new InvalidOperationException("SQLite generated telemetry does not match the fixture.");
            }

            _rows[index] = row;
        }
    }

    /// <summary>Reads stored generated telemetry values.</summary>
    /// <returns>Sum of scaled readings.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public long Stored() => Sum(_stored);

    /// <summary>Evaluates virtual generated telemetry values.</summary>
    /// <returns>Sum of scaled readings.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public long Virtual() => Sum(_virtual);

    /// <summary>Reads and totals a generated column over all prepared rows.</summary>
    /// <param name="column">Column to read.</param>
    /// <returns>Sum of scaled readings.</returns>
    private long Sum(Func<SqliteLogicalRow, object?> column)
    {
        long total = 0;
        foreach (var row in _rows)
        {
            total += (long)column(row)!;
        }

        return total;
    }
}
