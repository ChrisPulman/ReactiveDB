// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares per-row publication with bounded multi-client batching for the same rows.</summary>
[MemoryDiagnoser]
public class IoTIngestionBenchmarks
{
    /// <summary>Rows inserted by either path.</summary>
    private const int RowCount = 1024;

    /// <summary>Concurrent application clients and maximum batch size.</summary>
    private const int Clients = 16;

    /// <summary>Pending row capacity.</summary>
    private const int QueueCapacity = 64;

    /// <summary>Stable row mapping.</summary>
    private static readonly TableDefinition<int, int> Rows = new("telemetry", static row => row);

    /// <summary>Publishes each row through the existing write path.</summary>
    /// <returns>Completion after all rows commit.</returns>
    [Benchmark(Baseline = true)]
    public async Task PerRow()
    {
        var database = await CreateAsync();
        for (var row = 0; row < RowCount; row++)
        {
            _ = await database.WriteAsync(
                async (transaction, token) =>
            {
                _ = await transaction.Open(Rows).InsertAsync([row], token);
            },
                CancellationToken.None);
        }
    }

    /// <summary>Publishes the same rows with sixteen concurrent bounded producers.</summary>
    /// <returns>Completion after all acknowledgements.</returns>
    [Benchmark]
    public async Task Batched()
    {
        var database = await CreateAsync();
        await using var ingestion = new IoTIngestion<int, int>(database, Rows, QueueCapacity, Clients, TimeSpan.FromMilliseconds(1));
        var clients = new Task[Clients];
        for (var client = 0; client < Clients; client++)
        {
            clients[client] = ProduceAsync(ingestion, client);
        }

        await Task.WhenAll(clients);
    }

    /// <summary>Produces one client's disjoint sequence of telemetry keys.</summary>
    /// <param name="ingestion">Shared ingestion service.</param>
    /// <param name="client">Producer index.</param>
    /// <returns>Completion after all acknowledgements.</returns>
    private static async Task ProduceAsync(IoTIngestion<int, int> ingestion, int client)
    {
        for (var row = client; row < RowCount; row += Clients)
        {
            _ = await ingestion.InsertAsync(row);
        }
    }

    /// <summary>Creates an independent database per measurement.</summary>
    /// <returns>Empty initialized database.</returns>
    private static async Task<Database> CreateAsync()
    {
        var database = new Database();
        _ = await database.WriteAsync(CreateTable, CancellationToken.None);
        return database;
    }

    /// <summary>Creates the typed target table.</summary>
    /// <param name="transaction">Staging transaction.</param>
    /// <param name="token">Cancellation before staging.</param>
    /// <returns>Staging completion.</returns>
    private static ValueTask CreateTable(DatabaseTransaction transaction, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        _ = transaction.Create(Rows);
        return ValueTask.CompletedTask;
    }
}
