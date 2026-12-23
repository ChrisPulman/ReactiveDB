// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data.Common;
using BenchmarkDotNet.Attributes;
using ReactiveDB.Tests;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares atomic prepared batching with per-row commands in one transaction on a recording provider.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Relational atomic prepared batch")]
public class RelationalAtomicBenchmarks
{
    /// <summary>Number of telemetry commands per transaction.</summary>
    private const int RowCount = 1024;

    /// <summary>Shared parameterized insert statement.</summary>
    private const string Sql = "INSERT INTO telemetry VALUES (@id)";

    /// <summary>Identifier parameter name.</summary>
    private const string Parameter = "@id";

    /// <summary>Database opening a fresh recording provider for every transaction.</summary>
    private RelationalDatabase _database = null!;

    /// <summary>Configures one insert command and its reusable parameter.</summary>
    /// <param name="command">Provider command.</param>
    public static void Configure(DbCommand command)
    {
        command.CommandText = Sql;
        var parameter = command.CreateParameter();
        parameter.ParameterName = Parameter;
        _ = command.Parameters.Add(parameter);
    }

    /// <summary>Enumerates the same ordered telemetry identifiers for both paths.</summary>
    /// <returns>Input identifiers.</returns>
    public static async IAsyncEnumerable<int> Rows()
    {
        await Task.CompletedTask.ConfigureAwait(false);
        for (var index = 0; index < RowCount; index++)
        {
            yield return index;
        }
    }

    /// <summary>Creates the provider factory and validates command execution counts.</summary>
    /// <returns>Setup completion.</returns>
    /// <exception cref="InvalidOperationException">A transaction processes the wrong number of rows.</exception>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        _database = new(static () => new RecordingConnection { AffectedRows = 1 });
        if (await PreparedAtomic() != RowCount || await PerRowTransaction() != RowCount)
        {
            throw new InvalidOperationException("Unexpected relational atomic benchmark row count.");
        }
    }

    /// <summary>Prepares one command and executes the full input atomically.</summary>
    /// <returns>Number of executed input records.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task<long> PreparedAtomic() =>
        _database.ExecuteBatchAsync(Configure, Rows(), static (parameters, row) => parameters[Parameter].Value = row, CancellationToken.None);

    /// <summary>Executes one independently configured command per input within a single transaction.</summary>
    /// <returns>Number of executed input records.</returns>
    [Benchmark(Baseline = true)]
    public async Task<long> PerRowTransaction()
    {
        long count = 0;
        await _database.TransactionAsync(
            async (session, token) =>
            {
                await foreach (var row in Rows())
                {
                    _ = await session.ExecuteAsync(
                        static command => command.CommandText = Sql,
                        new Dictionary<string, object?> { [Parameter] = row },
                        token);
                    count++;
                }
            },
            CancellationToken.None);
        return count;
    }
}
