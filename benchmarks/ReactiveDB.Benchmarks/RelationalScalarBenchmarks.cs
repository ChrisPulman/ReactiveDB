// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data.Common;
using BenchmarkDotNet.Attributes;
using ReactiveDB.Tests;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares individual and prepared scalar executions on a recording provider.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Relational scalar execution")]
public class RelationalScalarBenchmarks
{
    /// <summary>Number of scalar executions in each session.</summary>
    private const int RowCount = 1024;

    /// <summary>Command parameter name.</summary>
    private const string Parameter = "@id";

    /// <summary>Identical parameterized command for both paths.</summary>
    private const string Sql = "SELECT @id";

    /// <summary>Database creating a fresh recording connection per transaction.</summary>
    private RelationalDatabase _database = null!;

    /// <summary>Creates the provider factory and verifies both scalar checksums.</summary>
    /// <returns>Setup completion.</returns>
    /// <exception cref="InvalidOperationException">Either execution path returns an unexpected checksum.</exception>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        _database = new(CreateConnection);
        if (await SingleAsync() != RowCount || await PreparedAsync() != RowCount)
        {
            throw new InvalidOperationException("Unexpected relational scalar benchmark checksum.");
        }
    }

    /// <summary>Runs individual scalar commands within one transaction session.</summary>
    /// <returns>Sum of the provider's scalar results.</returns>
    [Benchmark(Baseline = true)]
    public async Task<long> SingleAsync()
    {
        long sum = 0;
        await _database.TransactionAsync(
            async (session, token) =>
            {
                for (var index = 0; index < RowCount; index++)
                {
                    var result = await session.ExecuteScalarAsync(
                        static command => command.CommandText = Sql,
                        new Dictionary<string, object?> { [Parameter] = index },
                        token);
                    sum += (int)result.Value!;
                }
            },
            CancellationToken.None);
        return sum;
    }

    /// <summary>Runs one prepared scalar batch within one transaction session.</summary>
    /// <returns>Sum of the provider's scalar results.</returns>
    /// <exception cref="InvalidOperationException">The batch does not consume every input.</exception>
    [Benchmark]
    public async Task<long> PreparedAsync()
    {
        long sum = 0;
        await _database.TransactionAsync(
            async (session, token) =>
            {
                var count = await session.ExecuteScalarBatchAsync(
                    Configure,
                    Rows(),
                    static (parameters, row) => parameters[Parameter].Value = row,
                    (_, value) => sum += (int)value.Value!,
                    token);
                if (count != RowCount)
                {
                    throw new InvalidOperationException("Unexpected scalar batch execution count.");
                }
            },
            CancellationToken.None);
        return sum;
    }

    /// <summary>Configures a reusable prepared scalar command.</summary>
    /// <param name="command">Provider command.</param>
    private static void Configure(DbCommand command)
    {
        command.CommandText = Sql;
        var parameter = command.CreateParameter();
        parameter.ParameterName = Parameter;
        _ = command.Parameters.Add(parameter);
    }

    /// <summary>Produces the same sequence of input identifiers for the prepared batch.</summary>
    /// <returns>Input identifiers.</returns>
    private static async IAsyncEnumerable<int> Rows()
    {
        await Task.CompletedTask.ConfigureAwait(false);
        for (var index = 0; index < RowCount; index++)
        {
            yield return index;
        }
    }

    /// <summary>Creates a provider that returns one integer for every execution.</summary>
    /// <returns>A fresh recording connection and owned result table.</returns>
    private static RecordingConnection CreateConnection()
    {
        var connection = new RecordingConnection();
        _ = connection.Results.Columns.Add("value", typeof(int));
        _ = connection.Results.Rows.Add(1);
        return connection;
    }
}
