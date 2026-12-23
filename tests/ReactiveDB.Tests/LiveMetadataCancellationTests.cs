// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;

namespace ReactiveDB.Tests;

/// <summary>Checks metadata query cancellation and provider-reader cleanup.</summary>
public sealed class LiveMetadataCancellationTests
{
    /// <summary>Rejects pre-cancellation without acquiring a connection.</summary>
    /// <param name="provider">Provider dialect.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("sqlite")]
    [Arguments("postgres")]
    [Arguments("mysql")]
    [Arguments("sqlserver")]
    public async Task PreCanceledQueryDoesNotOpen(string provider)
    {
        var opened = false;
        var database = new RelationalDatabase(() =>
        {
            opened = true;
            return new RecordingConnection();
        });
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        await Assert.That(async () => await Schemas(provider, database, cancellation.Token).ToArrayAsync()).Throws<OperationCanceledException>();
        await Assert.That(opened).IsFalse();
    }

    /// <summary>Cancels after one row and disposes the reader, command and connection.</summary>
    /// <param name="provider">Provider dialect.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("sqlite")]
    [Arguments("postgres")]
    [Arguments("mysql")]
    [Arguments("sqlserver")]
    public async Task BetweenRowsCancellationCleansUp(string provider)
    {
        using var table = new DataTable();
        _ = table.Columns.Add("schema_name", typeof(string));
        _ = table.Rows.Add("first");
        _ = table.Rows.Add("second");
        await using var reader = table.CreateDataReader();
        var connection = new RecordingConnection { ReaderFactory = _ => reader };
        var database = new RelationalDatabase(() => connection);
        using var cancellation = new CancellationTokenSource();
        await using (var cursor = Schemas(provider, database, cancellation.Token).GetAsyncEnumerator())
        {
            await Assert.That(await cursor.MoveNextAsync()).IsTrue();
            await Assert.That(cursor.Current["schema_name"]).IsEqualTo("first");
            await cancellation.CancelAsync();
            await Assert.That(async () => await cursor.MoveNextAsync()).Throws<OperationCanceledException>();
        }

        await Assert.That(reader.IsClosed).IsTrue();
        await Assert.That(connection.Commands[0].Disposed).IsTrue();
        await Assert.That(connection.Disposed).IsTrue();
    }

    /// <summary>Dispatches the same metadata operation across all supported dialects.</summary>
    /// <param name="provider">Provider dialect.</param>
    /// <param name="database">Provider database.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>Lazy metadata rows.</returns>
    private static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Schemas(string provider, RelationalDatabase database, CancellationToken token) => provider switch
    {
        "sqlite" => SqliteLive.SchemasAsync(database, token),
        "postgres" => PostgreSqlLive.SchemasAsync(database, token),
        "mysql" => MySqlLive.SchemasAsync(database, token),
        _ => SqlServerLive.SchemasAsync(database, token),
    };
}
