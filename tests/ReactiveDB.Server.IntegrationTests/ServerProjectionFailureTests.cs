// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.Tests;

/// <summary>Checks rollback and reader cleanup when application projection fails on a live provider.</summary>
public sealed class ServerProjectionFailureTests
{
    /// <summary>Projected reading ordinal.</summary>
    private const int ReadingIndex = 2;

    /// <summary>Identifier reserved for this worker's mutable row.</summary>
    private const int WriteId = 1701;

    /// <summary>Application-specific projector failure message.</summary>
    private const string FailureMessage = "Application telemetry projection rejected the provider row.";

    /// <summary>Aborts an inserted row on projector failure and then successfully executes a fresh typed query.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ProjectionFailureRollsBackWriteAndReleasesReader()
    {
        var fixture = await ServerFixture.OpenAsync();
        var database = fixture.Database;
        var token = CancellationToken.None;
        var parameters = new Dictionary<string, object?> { ["@id"] = WriteId };
        _ = await database.ExecuteAsync(
            static command => command.CommandText = "DELETE FROM rx_writes WHERE id = @id",
            parameters,
            token);
        try
        {
            await Assert.That(async () => await database.TransactionAsync(
                async (session, transactionToken) =>
                {
                    _ = await session.ExecuteAsync(
                        static command => command.CommandText = "INSERT INTO rx_writes (id, device, reading) VALUES (@id, 'projection', 17)",
                        parameters,
                        transactionToken);
                    var rows = session.QueryAsync<int>(
                        static command => command.CommandText = "SELECT id, device, reading FROM rx_writes WHERE id = @id",
                        parameters,
                        static _ => throw new FormatException(FailureMessage),
                        transactionToken);
                    await foreach (var row in rows.WithCancellation(transactionToken))
                    {
                        _ = row;
                    }
                },
                token)).Throws<FormatException>();

            var count = await database.QueryAsync(
                static command => command.CommandText = "SELECT COUNT(*) FROM rx_writes WHERE id = @id",
                parameters,
                static record => Convert.ToInt64(record.GetValue(0), CultureInfo.InvariantCulture),
                token).SingleAsync(token);
            await Assert.That(count).IsEqualTo(0L);
            var projected = await database.QueryAsync(
                static command => command.CommandText = "SELECT id, device, reading FROM rx_events WHERE id = @id",
                new Dictionary<string, object?> { ["@id"] = 1 },
                static record => (record.GetInt32(0), record.GetString(1), record.GetInt32(ReadingIndex)),
                token).SingleAsync(token);
            const int expectedReading = 10;
            await Assert.That(projected).IsEqualTo((1, "alpha", expectedReading));
        }
        finally
        {
            _ = await database.ExecuteAsync(
                static command => command.CommandText = "DELETE FROM rx_writes WHERE id = @id",
                parameters,
                token);
        }
    }
}
