// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;
using System.Data.Common;
using BenchmarkDotNet.Attributes;
using ReactiveDB.Tests;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares prepared nonquery and returning batch overhead on the recording provider.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Prepared relational returning batch")]
public class RelationalReturningBenchmarks : IDisposable
{
    /// <summary>Number of input commands per atomic batch.</summary>
    private const int RowCount = 1024;

    /// <summary>Shared parameter name.</summary>
    private const string Parameter = "@id";

    /// <summary>Single-row provider result returned for every input command.</summary>
    private DataTable _table = null!;

    /// <summary>Database producing independent recording connections per batch.</summary>
    private RelationalDatabase _database = null!;

    /// <summary>Configures the prepared insert and reusable parameter.</summary>
    /// <param name="command">Provider command.</param>
    public static void Configure(DbCommand command)
    {
        command.CommandText = "INSERT INTO telemetry VALUES (@id)";
        var parameter = command.CreateParameter();
        parameter.ParameterName = Parameter;
        _ = command.Parameters.Add(parameter);
    }

    /// <summary>Produces repeatable input identifiers.</summary>
    /// <returns>Input rows.</returns>
    public static async IAsyncEnumerable<int> Rows()
    {
        await Task.CompletedTask.ConfigureAwait(false);
        for (var index = 0; index < RowCount; index++)
        {
            yield return index;
        }
    }

    /// <summary>Creates the fake result set and verifies input and returned-row counts.</summary>
    /// <returns>Setup completion.</returns>
    /// <exception cref="InvalidOperationException">A batch returns unexpected counts.</exception>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        _table = new();
        _ = _table.Columns.Add("id", typeof(int));
        _ = _table.Rows.Add(1);
        _database = new(() => new RecordingConnection { AffectedRows = 1, ReaderFactory = _ => _table.CreateDataReader() });
        var returning = await Returning();
        if (await Nonquery() != RowCount || returning.Commands != RowCount || returning.Checksum != RowCount)
        {
            throw new InvalidOperationException("Unexpected returning benchmark input or result count.");
        }
    }

    /// <summary>Disposes the reusable provider result table.</summary>
    [GlobalCleanup]
    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    /// <summary>Executes a prepared atomic batch without consuming returned records.</summary>
    /// <returns>Input command count.</returns>
    [Benchmark(Baseline = true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task<long> Nonquery() =>
        _database.ExecuteBatchAsync(Configure, Rows(), static (parameters, row) => parameters[Parameter].Value = row, CancellationToken.None);

    /// <summary>Executes a prepared atomic returning batch and consumes each provider result immediately.</summary>
    /// <returns>Input command count and returned-value checksum.</returns>
    [Benchmark]
    public async Task<(long Commands, long Checksum)> Returning()
    {
        long checksum = 0;
        var commands = await _database.ExecuteReturningBatchAsync(
            static command =>
            {
                Configure(command);
                command.CommandText = "INSERT INTO telemetry VALUES (@id) RETURNING id";
            },
            Rows(),
            static (parameters, row) => parameters[Parameter].Value = row,
            (_, record) => checksum += record.GetInt32(0),
            CancellationToken.None);
        return (commands, checksum);
    }

    /// <summary>Releases managed fixture resources on explicit disposal.</summary>
    /// <param name="disposing">Whether managed resources may be released.</param>
    protected virtual void Dispose(bool disposing)
    {
        if (disposing)
        {
            _table?.Dispose();
        }
    }
}
