// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.Tests;

/// <summary>Checks savepoint recovery against each live server provider.</summary>
public sealed class ServerSavepointTests
{
    /// <summary>Outer write before the savepoint.</summary>
    private const int BeforeId = 901;

    /// <summary>Write rolled back inside the savepoint.</summary>
    private const int DiscardedId = 902;

    /// <summary>Outer write after savepoint recovery.</summary>
    private const int AfterId = 903;

    /// <summary>Number of committed outer writes.</summary>
    private const int CommittedRows = 2;

    /// <summary>Application failure restores only inner writes and leaves the outer transaction able to commit.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CallbackFailureRestoresSavepointAndCommitsOuterWork()
    {
        var fixture = await ServerFixture.OpenAsync();
        var database = fixture.Database;
        await DeleteAsync(database);
        try
        {
            var failure = new InvalidOperationException("savepoint callback failure");
            await database.TransactionAsync(
                async (session, token) =>
                {
                    await InsertAsync(session, BeforeId, "outer-before", token);
                    var actual = await Assert.That(async () => await session.SavepointAsync(
                        async (child, childToken) =>
                        {
                            await InsertAsync(child, DiscardedId, "inner-discard", childToken);
                            throw failure;
                        },
                        token)).Throws<InvalidOperationException>();
                    await Assert.That(actual).IsSameReferenceAs(failure);
                    await InsertAsync(session, AfterId, "outer-after", token);
                },
                CancellationToken.None);

            var rows = await database.QueryAsync(
                static command => command.CommandText =
                    "SELECT id, device, reading FROM rx_writes WHERE id IN (@before, @discarded, @after) ORDER BY id",
                Parameters(),
                CancellationToken.None).ToArrayAsync();
            await Assert.That(rows.Length).IsEqualTo(CommittedRows);
            await CheckAsync(rows[0], BeforeId, "outer-before");
            await CheckAsync(rows[1], AfterId, "outer-after");
        }
        finally
        {
            await DeleteAsync(database);
        }
    }

    /// <summary>Inserts one row within the supplied transaction scope.</summary>
    /// <param name="session">Active parent or child session.</param>
    /// <param name="id">Allocated test identifier.</param>
    /// <param name="device">Test label.</param>
    /// <param name="token">Cancellation signal.</param>
    /// <returns>Operation completion.</returns>
    private static async Task InsertAsync(RelationalSession session, int id, string device, CancellationToken token)
    {
        var parameters = new Dictionary<string, object?> { ["@id"] = id, ["@device"] = device, ["@reading"] = id };
        var count = await session.ExecuteAsync(
            static command => command.CommandText = "INSERT INTO rx_writes (id, device, reading) VALUES (@id, @device, @reading)",
            parameters,
            token);
        await Assert.That(count).IsEqualTo(1);
    }

    /// <summary>Deletes only this test's allocated identifiers.</summary>
    /// <param name="database">Live provider database.</param>
    /// <returns>Operation completion.</returns>
    private static async Task DeleteAsync(RelationalDatabase database) =>
        _ = await database.ExecuteAsync(
            static command => command.CommandText = "DELETE FROM rx_writes WHERE id IN (@before, @discarded, @after)",
            Parameters(),
            CancellationToken.None);

    /// <summary>Creates the three owned identifier parameters.</summary>
    /// <returns>Parameterized identifier values.</returns>
    private static Dictionary<string, object?> Parameters() => new() { ["@before"] = BeforeId, ["@discarded"] = DiscardedId, ["@after"] = AfterId };

    /// <summary>Checks an outer row using provider-independent numeric conversion.</summary>
    /// <param name="row">Returned database row.</param>
    /// <param name="id">Expected identifier and reading.</param>
    /// <param name="device">Expected label.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckAsync(IReadOnlyDictionary<string, object?> row, int id, string device)
    {
        await Assert.That(Convert.ToInt64(row["id"], CultureInfo.InvariantCulture)).IsEqualTo((long)id);
        await Assert.That(row["device"]).IsEqualTo(device);
        await Assert.That(Convert.ToInt64(row["reading"], CultureInfo.InvariantCulture)).IsEqualTo((long)id);
    }
}
