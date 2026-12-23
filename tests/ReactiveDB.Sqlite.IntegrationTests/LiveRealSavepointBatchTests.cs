// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Microsoft.Data.Sqlite;

namespace ReactiveDB.Tests;

/// <summary>Checks nested savepoint rollback of partially executed batches using actual SQLite.</summary>
public sealed class LiveRealSavepointBatchTests
{
    /// <summary>First batch identifier.</summary>
    private const int Two = 2;

    /// <summary>Second batch identifier.</summary>
    private const int Three = 3;

    /// <summary>Outer transaction continuation identifier.</summary>
    private const long Four = 4;

    /// <summary>Outer savepoint continuation identifier.</summary>
    private const long Five = 5;

    /// <summary>Batch inputs fail after two successful inserts.</summary>
    private static readonly int[] BatchRows = [Two, Three, Two];

    /// <summary>A caught inner batch failure rolls back only its savepoint and permits outer work to commit.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NestedSavepointRollsBackBatchThenOuterTransactionContinues()
    {
        await using var anchor = await LiveRealFixture.OpenAsync();
        await LiveRealFixture.ExecuteAsync(anchor, static command => command.CommandText = "CREATE TABLE records(id INTEGER PRIMARY KEY)");
        var database = LiveRealFixture.Database(anchor);
        await database.TransactionAsync(
            async (session, token) =>
            {
                _ = await session.ExecuteAsync(static command => command.CommandText = "INSERT INTO records VALUES(1)", null, token);
                await session.SavepointAsync(
                    async (outer, outerToken) =>
                    {
                        await Assert.That(() => outer.SavepointAsync(
                            static (inner, innerToken) => inner.ExecuteBatchAsync(
                                static command =>
                                {
                                    command.CommandText = "INSERT INTO records VALUES(@id)";
                                    var parameter = command.CreateParameter();
                                    parameter.ParameterName = "@id";
                                    _ = command.Parameters.Add(parameter);
                                },
                                BatchRows.ToAsyncEnumerable(),
                                static (parameters, value) => parameters[0].Value = value,
                                innerToken),
                            outerToken)).Throws<SqliteException>();
                        _ = await outer.ExecuteAsync(static command => command.CommandText = "INSERT INTO records VALUES(5)", null, outerToken);
                    },
                    token);
                _ = await session.ExecuteAsync(static command => command.CommandText = "INSERT INTO records VALUES(4)", null, token);
            },
            CancellationToken.None);
        var rows = await database.QueryAsync(
            static command => command.CommandText = "SELECT id FROM records ORDER BY id",
            null,
            static record => record.GetInt64(0),
            CancellationToken.None).ToArrayAsync();
        const int expectedCount = 3;
        await Assert.That(rows.Length).IsEqualTo(expectedCount);
        await Assert.That(rows[0]).IsEqualTo(1L);
        await Assert.That(rows[1]).IsEqualTo(Four);
        await Assert.That(rows[Two]).IsEqualTo(Five);
    }
}
