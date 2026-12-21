// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;
using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

using ReactiveDB.Tests;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares relational dictionary materialization with typed record projection.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Relational row projection")]
public class RelationalProjectionBenchmarks : IDisposable
{
    /// <summary>Number of fixture rows.</summary>
    private const int RowCount = 1024;

    /// <summary>Frequency of non-null labels.</summary>
    private const int LabelPeriod = 2;

    /// <summary>Ordinal of the optional label column.</summary>
    private const int LabelOrdinal = 2;

    /// <summary>In-memory source data.</summary>
    private DataTable _table = null!;

    /// <summary>Database producing an in-memory provider connection for each query.</summary>
    private RelationalDatabase _database = null!;

    /// <summary>Creates a deterministic fixture and checks both materializations.</summary>
    /// <returns>Setup completion.</returns>
    /// <exception cref="InvalidOperationException">The results differ from the fixture.</exception>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        _table = new();
        _ = _table.Columns.Add("id", typeof(int));
        _ = _table.Columns.Add("reading", typeof(double));
        _ = _table.Columns.Add("label", typeof(string));
        for (var index = 0; index < RowCount; index++)
        {
            _ = _table.Rows.Add(index, (double)index, index % LabelPeriod == 0 ? "active" : DBNull.Value);
        }

        _database = new(() => new RecordingConnection { ReaderFactory = _ => _table.CreateDataReader() });
        var dictionaries = await DictionaryAsync();
        var projected = await ProjectedAsync();
        if (dictionaries.Length != RowCount || projected.Length != RowCount)
        {
            throw new InvalidOperationException("Unexpected relational fixture row count.");
        }

        for (var index = 0; index < RowCount; index++)
        {
            CheckRow(dictionaries[index], projected[index], index);
        }
    }

    /// <summary>Disposes the in-memory fixture.</summary>
    [GlobalCleanup]
    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    /// <summary>Materializes each row as a dictionary.</summary>
    /// <returns>Materialized dictionaries.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> DictionaryAsync() =>
        _database.QueryAsync(static command => command.CommandText = "SELECT telemetry", null, CancellationToken.None).ToArrayAsync();

    /// <summary>Projects each record into a typed value.</summary>
    /// <returns>Materialized typed rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<TelemetryRow[]> ProjectedAsync() =>
        _database.QueryAsync(
            static command => command.CommandText = "SELECT telemetry",
            null,
            static record => new TelemetryRow(record.GetInt32(0), record.GetDouble(1), record.IsDBNull(LabelOrdinal) ? null : record.GetString(LabelOrdinal)),
            CancellationToken.None).ToArrayAsync();

    /// <summary>Disposes the fixture when releasing managed resources.</summary>
    /// <param name="disposing">Whether managed resources should be released.</param>
    protected virtual void Dispose(bool disposing)
    {
        if (disposing)
        {
            _table?.Dispose();
        }
    }

    /// <summary>Checks a projected row against both the dictionary and fixture.</summary>
    /// <param name="row">Dictionary row.</param>
    /// <param name="value">Projected row.</param>
    /// <param name="index">Expected identifier.</param>
    /// <exception cref="InvalidOperationException">A value differs.</exception>
    private static void CheckRow(IReadOnlyDictionary<string, object?> row, TelemetryRow value, int index)
    {
        if (!Equals(row["id"], value.Id) || !Equals(row["reading"], value.Reading) || !Equals(row["label"], value.Label)
            || value.Id != index || BitConverter.DoubleToInt64Bits(value.Reading) != BitConverter.DoubleToInt64Bits(index)
            || value.Label != (index % LabelPeriod == 0 ? "active" : null))
        {
            throw new InvalidOperationException("Relational projection differs from the fixture.");
        }
    }

    /// <summary>Detached telemetry reading.</summary>
    /// <param name="Id">Reading identifier.</param>
    /// <param name="Reading">Reading value.</param>
    /// <param name="Label">Optional label.</param>
    [System.Diagnostics.DebuggerDisplay("{Id}: {Reading}")]
    public readonly record struct TelemetryRow(int Id, double Reading, string? Label);
}
