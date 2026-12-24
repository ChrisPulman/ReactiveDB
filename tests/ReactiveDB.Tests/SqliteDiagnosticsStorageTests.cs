// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;

namespace ReactiveDB.Tests;

/// <summary>Checks SQLite storage diagnostics with a recording provider.</summary>
public sealed class SqliteDiagnosticsStorageTests
{
    /// <summary>Schema identifier containing SQL syntax and a double quote.</summary>
    private const string Schema = "odd'\" OR 1=1 --";

    /// <summary>Safely quoted schema identifier.</summary>
    private const string QuotedSchema = "\"odd'\"\" OR 1=1 --\"";

    /// <summary>Expected command with six SQLite PRAGMAs.</summary>
    private const string ExpectedSql = "PRAGMA " + QuotedSchema + ".page_size;PRAGMA " + QuotedSchema + ".page_count;PRAGMA "
        + QuotedSchema + ".freelist_count;PRAGMA " + QuotedSchema + ".schema_version;PRAGMA " + QuotedSchema + ".user_version;PRAGMA "
        + QuotedSchema + ".application_id";

    /// <summary>Provider page size.</summary>
    private const long PageSize = 4096;

    /// <summary>Provider page count.</summary>
    private const long PageCount = 12;

    /// <summary>Provider free page count.</summary>
    private const long FreePages = 2;

    /// <summary>Provider schema version.</summary>
    private const long SchemaVersion = 5;

    /// <summary>Provider user version.</summary>
    private const long UserVersion = 6;

    /// <summary>Provider application identifier.</summary>
    private const long ApplicationId = 7;

    /// <summary>Result values in pragma order.</summary>
    private static readonly long[] Values = [PageSize, PageCount, FreePages, SchemaVersion, UserVersion, ApplicationId];

    /// <summary>Storage diagnostics quote the schema and acquire a new connection on each enumeration.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task StorageIsQuotedColdAndRepeatable()
    {
        var connections = new List<RecordingConnection>();
        var database = SqliteLive.Connect(() =>
        {
            var connection = CreateConnection("valid");
            connections.Add(connection);
            return connection;
        });
        var query = SqliteLive.StorageAsync(database, Schema, CancellationToken.None);
        await Assert.That(connections.Count).IsEqualTo(0);
        var first = await query.ToArrayAsync();
        await Assert.That(connections.Count).IsEqualTo(1);
        var second = await query.ToArrayAsync();
        const int enumerations = 2;
        await Assert.That(connections.Count).IsEqualTo(enumerations);
        await Assert.That(first.Length).IsEqualTo(1);
        await Assert.That(second.Length).IsEqualTo(1);
        await AssertRowAsync(first[0]);
        await AssertRowAsync(second[0]);
        foreach (var connection in connections)
        {
            await AssertCommandAsync(connection);
        }
    }

    /// <summary>Reads all results with distinct operation and enumeration cancellation tokens.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task StorageCompletesWithLinkedCancellation()
    {
        using var operation = new CancellationTokenSource();
        using var consumer = new CancellationTokenSource();
        var connection = CreateConnection("valid");
        var database = SqliteLive.Connect(() => connection);
        var query = SqliteLive.StorageAsync(database, Schema, operation.Token);
        await using var cursor = query.GetAsyncEnumerator(consumer.Token);
        await Assert.That(await cursor.MoveNextAsync()).IsTrue();
        await AssertRowAsync(cursor.Current);
        await Assert.That(await cursor.MoveNextAsync()).IsFalse();
        await AssertCommandAsync(connection);
    }

    /// <summary>Missing result sets, empty sets and database-null values are rejected.</summary>
    /// <param name="scenario">Provider defect.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("missing")]
    [Arguments("empty")]
    [Arguments("null")]
    public async Task RejectsIncompletePragmaResults(string scenario)
    {
        var connection = CreateConnection(scenario);
        var database = SqliteLive.Connect(() => connection);
        var query = SqliteLive.StorageAsync(database, Schema, CancellationToken.None);
        await Assert.That(async () => await query.ToArrayAsync()).Throws<InvalidDataException>();
        await AssertCommandAsync(connection);
    }

    /// <summary>Checks the six projected diagnostic values.</summary>
    /// <param name="row">Detached provider row.</param>
    /// <returns>A task representing the asynchronous assertions.</returns>
    private static async Task AssertRowAsync(IReadOnlyDictionary<string, object?> row)
    {
        await Assert.That(row["page_size"]).IsEqualTo(PageSize);
        await Assert.That(row["page_count"]).IsEqualTo(PageCount);
        await Assert.That(row["free_pages"]).IsEqualTo(FreePages);
        await Assert.That(row["schema_version"]).IsEqualTo(SchemaVersion);
        await Assert.That(row["user_version"]).IsEqualTo(UserVersion);
        await Assert.That(row["application_id"]).IsEqualTo(ApplicationId);
    }

    /// <summary>Checks exact quoted SQL, lack of parameters and provider ownership.</summary>
    /// <param name="connection">Completed provider connection.</param>
    /// <returns>A task representing the asynchronous assertions.</returns>
    private static async Task AssertCommandAsync(RecordingConnection connection)
    {
        await Assert.That(connection.Commands.Count).IsEqualTo(1);
        var command = connection.Commands[0];
        await Assert.That(command.CommandText).IsEqualTo(ExpectedSql);
        await Assert.That(command.Parameters.Count).IsEqualTo(0);
        await Assert.That(command.Reader!.IsClosed).IsTrue();
        await Assert.That(command.Disposed).IsTrue();
        await Assert.That(connection.Disposed).IsTrue();
    }

    /// <summary>Creates six single-column result sets or an intentionally malformed sequence.</summary>
    /// <param name="scenario">Requested provider behavior.</param>
    /// <returns>A fresh recording connection.</returns>
    private static RecordingConnection CreateConnection(string scenario)
    {
        var count = scenario == "missing" ? 1 : Values.Length;
        var tables = new DataTable[count];
        for (var index = 0; index < tables.Length; index++)
        {
            var table = new DataTable();
            _ = table.Columns.Add("value", typeof(long));
            if (scenario != "empty" || index != 1)
            {
                _ = table.Rows.Add(scenario == "null" && index == tables.Length - 1 ? DBNull.Value : Values[index]);
            }

            tables[index] = table;
        }

        return new RecordingConnection { ReaderFactory = _ => new DataTableReader(tables) };
    }
}
