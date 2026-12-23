// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;
using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;
using ReactiveDB.Tests;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares dictionary and typed materialization across multiple relational result sets.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Relational multiple result materialization")]
public class RelationalResultsBenchmarks : IDisposable
{
    /// <summary>Number of telemetry rows in each nonempty result set.</summary>
    private const int RowsPerSet = 1024;

    /// <summary>Number of nonempty provider result sets.</summary>
    private const int SetCount = 2;

    /// <summary>Reusable provider tables.</summary>
    private DataTable[] _tables = [];

    /// <summary>Database creating independent recording connections and readers.</summary>
    private RelationalDatabase _database = null!;

    /// <summary>Creates provider results and verifies both value and result-position projections.</summary>
    /// <returns>Setup completion.</returns>
    /// <exception cref="InvalidOperationException">Materialized results differ from the fixture.</exception>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        _tables = new DataTable[SetCount];
        for (var set = 0; set < SetCount; set++)
        {
            var table = new DataTable();
            _tables[set] = table;
            _ = table.Columns.Add("id", typeof(int));
            _ = table.Columns.Add("reading", typeof(double));
            for (var index = 0; index < RowsPerSet; index++)
            {
                var id = (set * RowsPerSet) + index;
                _ = table.Rows.Add(id, (double)id);
            }
        }

        _database = new(() => new RecordingConnection { ReaderFactory = _ => new DataTableReader(_tables) });
        var dictionaries = await Dictionaries();
        var typed = await Typed();
        if (dictionaries.Length != RowsPerSet * SetCount || typed.Length != dictionaries.Length)
        {
            throw new InvalidOperationException("Unexpected relational multiple-result count.");
        }

        for (var index = 0; index < typed.Length; index++)
        {
            var set = index / RowsPerSet;
            var row = index % RowsPerSet;
            var position = (typed[index].ResultIndex, typed[index].RowIndex, dictionaries[index].ResultIndex, dictionaries[index].RowIndex);
            var values = (typed[index].Value, dictionaries[index].Value["id"], dictionaries[index].Value["reading"]);
            if (position != (set, row, set, row) || !values.Equals((new Reading(index, index), (object?)index, (object?)(double)index)))
            {
                throw new InvalidOperationException("Unexpected relational multiple-result projection.");
            }
        }
    }

    /// <summary>Disposes all in-memory provider tables.</summary>
    [GlobalCleanup]
    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    /// <summary>Materializes each provider row as a dictionary with result-set coordinates.</summary>
    /// <returns>Dictionary result records.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<RelationalResult<IReadOnlyDictionary<string, object?>>[]> Dictionaries() =>
        _database.QueryMultipleAsync(static command => command.CommandText = "SELECT telemetry; SELECT telemetry", null, CancellationToken.None).ToArrayAsync();

    /// <summary>Projects provider records directly into typed values with identical result-set coordinates.</summary>
    /// <returns>Typed result records.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<RelationalResult<Reading>[]> Typed() =>
        _database.QueryMultipleAsync(
            static command => command.CommandText = "SELECT telemetry; SELECT telemetry",
            null,
            static (_, record) => new Reading(record.GetInt32(0), record.GetDouble(1)),
            CancellationToken.None).ToArrayAsync();

    /// <summary>Releases managed provider fixtures during explicit disposal.</summary>
    /// <param name="disposing">Whether managed resources may be released.</param>
    protected virtual void Dispose(bool disposing)
    {
        if (disposing)
        {
            foreach (var table in _tables)
            {
                table.Dispose();
            }
        }
    }

    /// <summary>Typed telemetry result value.</summary>
    /// <param name="Id">Telemetry identifier.</param>
    /// <param name="Value">Telemetry reading.</param>
    [System.Diagnostics.DebuggerDisplay("Id={Id}, Value={Value}")]
    public readonly record struct Reading(int Id, double Value);
}
