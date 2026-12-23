// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;
using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;
using ReactiveDB.Tests;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares live scan query construction and dictionary versus typed projection on a recording provider.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("PostgreSQL live scan projection")]
public class LiveScanBenchmarks : IDisposable
{
    /// <summary>Number of provider-returned telemetry rows.</summary>
    private const int RowCount = 1024;

    /// <summary>Measurement value column.</summary>
    private const string ReadingColumn = "reading";

    /// <summary>In-memory provider result set.</summary>
    private DataTable _table = null!;

    /// <summary>Database producing a fresh recording connection for each scan.</summary>
    private RelationalDatabase _database = null!;

    /// <summary>Shared projection, filter and ordering request included in SQL construction.</summary>
    private RelationalScan _options = null!;

    /// <summary>Creates deterministic provider results and checks both scan projections.</summary>
    /// <returns>Setup completion.</returns>
    /// <exception cref="InvalidOperationException">Projection results differ from the provider fixture.</exception>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        _table = new();
        _ = _table.Columns.Add("id", typeof(int));
        _ = _table.Columns.Add(ReadingColumn, typeof(double));
        for (var index = 0; index < RowCount; index++)
        {
            _ = _table.Rows.Add(index, (double)index);
        }

        _database = new(() => new RecordingConnection { ReaderFactory = _ => _table.CreateDataReader() });
        _options = new() { Columns = ["id", ReadingColumn], Filters = [new("id", RelationalComparison.GreaterThanOrEqual, 0)], OrderBy = [new("id", false)] };
        var dictionaries = await DictionaryScan();
        var typed = await TypedScan();
        if (dictionaries.Length != RowCount || typed.Length != RowCount)
        {
            throw new InvalidOperationException("Unexpected live scan result count.");
        }

        for (var index = 0; index < RowCount; index++)
        {
            if (!Equals(dictionaries[index]["id"], index) || !Equals(dictionaries[index][ReadingColumn], (double)index)
                || typed[index] != new Reading(index, index))
            {
                throw new InvalidOperationException("Unexpected live scan projected value.");
            }
        }
    }

    /// <summary>Releases the in-memory provider fixture.</summary>
    [GlobalCleanup]
    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    /// <summary>Constructs SQL and materializes dictionary rows through the PostgreSQL live adapter.</summary>
    /// <returns>Projected dictionaries.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> DictionaryScan() =>
        PostgreSqlLive.ScanAsync(_database, "telemetry", "public", _options, CancellationToken.None).ToArrayAsync();

    /// <summary>Constructs the same SQL and projects records directly to typed values.</summary>
    /// <returns>Typed readings.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<Reading[]> TypedScan() =>
        PostgreSqlLive.ScanAsync(_database, "telemetry", "public", _options, static row => new Reading(row.GetInt32(0), row.GetDouble(1)), CancellationToken.None).ToArrayAsync();

    /// <summary>Releases managed resources when explicitly disposed.</summary>
    /// <param name="disposing">Whether managed resources may be released.</param>
    protected virtual void Dispose(bool disposing)
    {
        if (disposing)
        {
            _table?.Dispose();
        }
    }

    /// <summary>Typed telemetry projection.</summary>
    /// <param name="Id">Provider identifier.</param>
    /// <param name="Value">Provider reading.</param>
    [System.Diagnostics.DebuggerDisplay("Id = {Id}, Value = {Value}")]
    public readonly record struct Reading(int Id, double Value);
}
