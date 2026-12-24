// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks atomic scalar returning batches against an actual in-memory SQLite provider.</summary>
public sealed class LiveRealScalarReturningTests
{
    /// <summary>Commits generated identifiers or rolls back all inserts after a receive failure.</summary>
    /// <param name="fail">Whether the second receive callback fails.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ScalarReturningBatchIsAtomic(bool fail)
    {
        await using var anchor = await LiveRealFixture.OpenAsync();
        var database = LiveRealFixture.Database(anchor);
        await LiveRealFixture.ExecuteAsync(anchor, static command => command.CommandText = "CREATE TABLE items(id INTEGER PRIMARY KEY, label TEXT NOT NULL)");
        string[] input = ["first", "second", "third"];
        var ids = new List<long>();
        var failure = new IOException("receive failed");
        var operation = database.ExecuteScalarBatchAsync(
            static command =>
            {
                command.CommandText = "INSERT INTO items(label) VALUES (@label) RETURNING id";
                var parameter = command.CreateParameter();
                parameter.ParameterName = "@label";
                _ = command.Parameters.Add(parameter);
            },
            input.ToAsyncEnumerable(),
            static (parameters, label) => parameters["@label"].Value = label,
            (_, result) =>
            {
                ids.Add((long)result.Value!);
                const int failAt = 2;
                if (fail && ids.Count == failAt)
                {
                    throw failure;
                }
            },
            CancellationToken.None);
        if (fail)
        {
            var thrown = await Assert.That(async () => await operation).Throws<IOException>();
            await Assert.That(thrown).IsSameReferenceAs(failure);
        }
        else
        {
            await Assert.That(await operation).IsEqualTo((long)input.Length);
            for (var index = 0; index < input.Length; index++)
            {
                await Assert.That(ids[index]).IsEqualTo((long)index + 1);
            }
        }

        var rows = await database.QueryAsync(
            static command => command.CommandText = "SELECT id, label FROM items ORDER BY id",
            null,
            CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(fail ? 0 : input.Length);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index]["id"]).IsEqualTo(ids[index]);
            await Assert.That(rows[index]["label"]).IsEqualTo(input[index]);
        }
    }
}
