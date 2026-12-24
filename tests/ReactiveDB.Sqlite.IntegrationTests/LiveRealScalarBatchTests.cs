// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;
using System.Data.Common;

namespace ReactiveDB.Tests;

/// <summary>Checks reusable scalar lookup commands with actual SQLite parameter and transaction behavior.</summary>
public sealed class LiveRealScalarBatchTests
{
    /// <summary>The lookup key parameter.</summary>
    private const string Key = "@id";

    /// <summary>The second lookup key.</summary>
    private const int Second = 2;

    /// <summary>The third lookup key.</summary>
    private const int Third = 3;

    /// <summary>A key absent from the fixture.</summary>
    private const int Missing = 99;

    /// <summary>The first stored scalar value.</summary>
    private const long FirstValue = 11;

    /// <summary>The third stored scalar value.</summary>
    private const long ThirdValue = 33;

    /// <summary>The updated value within the reusable transaction.</summary>
    private const long UpdatedValue = 44;

    /// <summary>The number of lookups in the first batch.</summary>
    private const int LookupCount = 7;

    /// <summary>The number of mutable lookup rows.</summary>
    private const int MutableCount = 5;

    /// <summary>A prepared command distinguishes actual values, SQL NULL, absent keys and omitted bindings on every iteration.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RepeatedLookupsResetParameters()
    {
        await using var anchor = await LiveRealFixture.OpenAsync();
        await LiveRealFixture.ExecuteAsync(anchor, static command =>
            command.CommandText = "CREATE TABLE lookups(id INTEGER PRIMARY KEY,value INTEGER); INSERT INTO lookups VALUES(1,11),(2,NULL),(3,33)");
        var database = LiveRealFixture.Database(anchor);
        (int? Key, bool Assign, bool HasRow, bool IsNull, long? Value)[] input =
        [
            (1, true, true, false, FirstValue),
            (Second, true, true, true, null),
            (Missing, true, false, false, null),
            (null, true, false, false, null),
            (1, true, true, false, FirstValue),
            (Third, false, false, false, null),
            (Third, true, true, false, ThirdValue),
        ];
        var results = new List<RelationalScalar>();
        var configurations = 0;
        var count = await database.ExecuteScalarBatchAsync(
            command =>
            {
                configurations++;
                Configure(command);
            },
            input.ToAsyncEnumerable(),
            static (parameters, row) =>
            {
                if (row.Assign)
                {
                    parameters[Key].Value = row.Key;
                }
            },
            (_, scalar) => results.Add(scalar),
            CancellationToken.None);
        await Assert.That(count).IsEqualTo((long)LookupCount);
        await Assert.That(configurations).IsEqualTo(1);
        await Assert.That(results.Count).IsEqualTo(LookupCount);
        for (var index = 0; index < input.Length; index++)
        {
            await Assert.That(results[index].HasRow).IsEqualTo(input[index].HasRow);
            await Assert.That(results[index].IsNull).IsEqualTo(input[index].IsNull);
            await Assert.That(results[index].Value).IsEqualTo((object?)input[index].Value);
            if (input[index].Value.HasValue)
            {
                await Assert.That((long)results[index].Value!).IsEqualTo(input[index].Value.GetValueOrDefault());
            }
        }
    }

    /// <summary>A mutable binding list can be reused between executions and the session accepts another batch after intervening writes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MutableInputsAndTransactionReuse()
    {
        await using var anchor = await LiveRealFixture.OpenAsync();
        await LiveRealFixture.ExecuteAsync(anchor, static command =>
            command.CommandText = "CREATE TABLE lookups(id INTEGER PRIMARY KEY,value INTEGER); INSERT INTO lookups VALUES(1,11),(2,NULL),(3,33)");
        var database = LiveRealFixture.Database(anchor);
        var first = new List<RelationalScalar>();
        var second = new List<RelationalScalar>();
        await database.TransactionAsync(
            async (session, token) =>
            {
                var count = await session.ExecuteScalarBatchAsync(
                    Configure,
                    MutableRows(),
                    static (parameters, row) =>
                    {
                        if (row.Count != 0)
                        {
                            parameters[Key].Value = row[0];
                        }
                    },
                    (_, scalar) => first.Add(scalar),
                    token);
                await Assert.That(count).IsEqualTo((long)MutableCount);
                _ = await session.ExecuteAsync(
                    static command => command.CommandText = "UPDATE lookups SET value=@value WHERE id=@id",
                    new Dictionary<string, object?> { ["@value"] = UpdatedValue, [Key] = 1 },
                    token);
                int[] keys = [1, Third];
                var next = await session.ExecuteScalarBatchAsync(
                    Configure,
                    keys.ToAsyncEnumerable(),
                    static (parameters, key) => parameters[Key].Value = key,
                    (_, scalar) => second.Add(scalar),
                    token);
                await Assert.That(next).IsEqualTo((long)Second);
            },
            CancellationToken.None);
        await Assert.That(first.Count).IsEqualTo(MutableCount);
        await Assert.That((long)first[0].Value!).IsEqualTo(FirstValue);
        await Assert.That(first[1].HasRow).IsTrue();
        await Assert.That(first[1].IsNull).IsTrue();
        await Assert.That(first[Second].HasRow).IsFalse();
        await Assert.That(first[Third].HasRow).IsFalse();
        await Assert.That((long)first[MutableCount - 1].Value!).IsEqualTo(ThirdValue);
        await Assert.That(second.Count).IsEqualTo(Second);
        await Assert.That((long)second[0].Value!).IsEqualTo(UpdatedValue);
        await Assert.That((long)second[1].Value!).IsEqualTo(ThirdValue);
        var committed = await database.QueryAsync(
            static command => command.CommandText = "SELECT value FROM lookups WHERE id=1",
            null,
            static row => row.GetInt64(0),
            CancellationToken.None).ToArrayAsync(CancellationToken.None);
        await Assert.That(committed.Length).IsEqualTo(1);
        await Assert.That(committed[0]).IsEqualTo(UpdatedValue);
    }

    /// <summary>Defines one parameter reused by each prepared lookup.</summary>
    /// <param name="command">Provider command.</param>
    private static void Configure(DbCommand command)
    {
        command.CommandText = "SELECT value FROM lookups WHERE id=@id";
        var parameter = command.CreateParameter();
        parameter.ParameterName = Key;
        parameter.DbType = DbType.Int32;
        parameter.Value = DBNull.Value;
        _ = command.Parameters.Add(parameter);
    }

    /// <summary>Reuses one list while changing its value and clearing it between successful executions.</summary>
    /// <returns>Mutable binding inputs in execution order.</returns>
    private static async IAsyncEnumerable<IReadOnlyList<object?>> MutableRows()
    {
        await Task.CompletedTask;
        var row = new List<object?> { 1 };
        yield return row;
        row[0] = Second;
        yield return row;
        row[0] = null;
        yield return row;
        row.Clear();
        yield return row;
        row.Add(Third);
        yield return row;
    }
}
