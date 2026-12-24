// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data.Common;

namespace ReactiveDB.Tests;

/// <summary>Checks returned generated keys and conditional UPSERT rows using actual in-memory SQLite.</summary>
public sealed class LiveRealReturningTests
{
    /// <summary>The input value parameter.</summary>
    private const string ValueParameter = "@value";

    /// <summary>The input identifier parameter.</summary>
    private const string IdParameter = "@id";

    /// <summary>The number of generated keys.</summary>
    private const int Two = 2;

    /// <summary>The replacement value.</summary>
    private const int Twenty = 20;

    /// <summary>The inserted second value.</summary>
    private const int Thirty = 30;

    /// <summary>The names submitted for generated identifiers.</summary>
    private static readonly string[] Names = ["first", "second"];

    /// <summary>Generated identifiers are delivered with their original batch inputs and committed rows.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task GeneratedKeysMapToInputs()
    {
        await using var anchor = await LiveRealFixture.OpenAsync();
        await LiveRealFixture.ExecuteAsync(anchor, static command => command.CommandText = "CREATE TABLE items(id INTEGER PRIMARY KEY, value TEXT NOT NULL)");
        var database = LiveRealFixture.Database(anchor);
        var received = new List<(string Input, long Id)>();
        var executed = await database.ExecuteReturningBatchAsync(
            static command =>
            {
                command.CommandText = "INSERT INTO items(value) VALUES(@value) RETURNING id";
                AddParameter(command, ValueParameter);
            },
            Names.ToAsyncEnumerable(),
            static (parameters, value) => parameters[ValueParameter].Value = value,
            (input, record) => received.Add((input, record.GetInt64(0))),
            CancellationToken.None);
        await Assert.That(executed).IsEqualTo((long)Two);
        await Assert.That(received.Count).IsEqualTo(Two);
        await Assert.That(received[0]).IsEqualTo(("first", 1L));
        await Assert.That(received[1]).IsEqualTo(("second", (long)Two));
        var stored = await database.QueryAsync(
            static command => command.CommandText = "SELECT id FROM items ORDER BY id",
            null,
            static row => row.GetInt64(0),
            CancellationToken.None).ToArrayAsync();
        await Assert.That(stored.Length).IsEqualTo(Two);
    }

    /// <summary>A no-change UPSERT returns no row while changed and inserted commands each return one row.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ConditionalUpsertReturnsZeroOrOneRows()
    {
        await using var anchor = await LiveRealFixture.OpenAsync();
        await LiveRealFixture.ExecuteAsync(anchor, static command => command.CommandText = "CREATE TABLE items(id INTEGER PRIMARY KEY, value INTEGER); INSERT INTO items VALUES(1,10)");
        var database = LiveRealFixture.Database(anchor);
        const int ten = 10;
        (int Id, int Value)[] inputs = [(1, ten), (1, Twenty), (Two, Thirty)];
        var received = new List<(int InputId, long Id, long Value)>();
        await database.TransactionAsync(
            async (session, token) =>
            {
                var executed = await session.ExecuteReturningBatchAsync(
                    static command =>
                    {
                        command.CommandText = "INSERT INTO items(id,value) VALUES(@id,@value) ON CONFLICT(id) "
                            + "DO UPDATE SET value=excluded.value WHERE items.value<>excluded.value RETURNING id,value";
                        AddParameter(command, IdParameter);
                        AddParameter(command, ValueParameter);
                    },
                    inputs.ToAsyncEnumerable(),
                    static (parameters, input) =>
                    {
                        parameters[IdParameter].Value = input.Id;
                        parameters[ValueParameter].Value = input.Value;
                    },
                    (input, record) => received.Add((input.Id, record.GetInt64(0), record.GetInt64(1))),
                    token);
                const long commands = 3;
                await Assert.That(executed).IsEqualTo(commands);
            },
            CancellationToken.None);
        await Assert.That(received.Count).IsEqualTo(Two);
        await Assert.That(received[0]).IsEqualTo((1, 1L, (long)Twenty));
        await Assert.That(received[1]).IsEqualTo((Two, (long)Two, (long)Thirty));
    }

    /// <summary>Declares a reusable provider parameter.</summary>
    /// <param name="command">Prepared command.</param>
    /// <param name="name">Parameter name.</param>
    private static void AddParameter(DbCommand command, string name)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        _ = command.Parameters.Add(parameter);
    }
}
