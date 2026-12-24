// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks partial typed reader disposal and session operation guards against real server providers.</summary>
public sealed class ServerReaderTests
{
    /// <summary>The first identifier reserved for this worker.</summary>
    private const int FirstWriteId = 1401;

    /// <summary>The identifier reserved for the overlap case.</summary>
    private const int OverlapWriteId = 1402;

    /// <summary>The retained write value.</summary>
    private const int Reading = 14;

    /// <summary>The write key parameter.</summary>
    private const string IdParameter = "@id";

    /// <summary>A partial typed reader releases the session for writes and commit, including after a rejected overlapping command.</summary>
    /// <param name="attemptOverlap">Whether to attempt another command while the reader is active.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task PartialTypedReaderAllowsSessionReuse(bool attemptOverlap)
    {
        var fixture = await ServerFixture.OpenAsync();
        var id = attemptOverlap ? OverlapWriteId : FirstWriteId;
        var key = new Dictionary<string, object?> { [IdParameter] = id };
        await fixture.Database.TransactionAsync(
            async (session, token) =>
            {
                var rows = session.QueryAsync(
                    static command => command.CommandText = "SELECT id FROM rx_events ORDER BY id",
                    null,
                    static record => record.GetInt32(0),
                    token);
                await using (var cursor = rows.GetAsyncEnumerator(token))
                {
                    await Assert.That(await cursor.MoveNextAsync()).IsTrue();
                    await Assert.That(cursor.Current).IsEqualTo(1);
                    if (attemptOverlap)
                    {
                        await Assert.That(() => session.ExecuteAsync(
                            static command => command.CommandText = "SELECT id FROM rx_events WHERE id=1",
                            null,
                            token)).Throws<InvalidOperationException>();
                    }
                }

                var affected = await session.ExecuteAsync(
                    static command => command.CommandText = "INSERT INTO rx_writes(id,device,reading) VALUES(@id,@device,@reading)",
                    new Dictionary<string, object?> { [IdParameter] = id, ["@device"] = "reader-reused", ["@reading"] = Reading },
                    token);
                await Assert.That(affected).IsEqualTo(1);
                var observed = await session.QueryAsync(
                    static command => command.CommandText = "SELECT reading FROM rx_writes WHERE id=@id",
                    key,
                    static record => record.GetInt32(0),
                    token).ToArrayAsync(token);
                await Assert.That(observed.Length).IsEqualTo(1);
                await Assert.That(observed[0]).IsEqualTo(Reading);
            },
            CancellationToken.None);
        var committed = await fixture.Database.QueryAsync(
            static command => command.CommandText = "SELECT reading FROM rx_writes WHERE id=@id",
            key,
            static record => record.GetInt32(0),
            CancellationToken.None).ToArrayAsync(CancellationToken.None);
        await Assert.That(committed.Length).IsEqualTo(1);
        await Assert.That(committed[0]).IsEqualTo(Reading);
    }
}
