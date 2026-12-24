// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.Tests;

/// <summary>Checks independent live readers on one relational database.</summary>
public sealed class ServerReaderConcurrencyTests
{
    /// <summary>Identifier column.</summary>
    private const string Id = "id";

    /// <summary>Device column.</summary>
    private const string Device = "device";

    /// <summary>Device name shared by two fixture rows.</summary>
    private const string Alpha = "alpha";

    /// <summary>Second fixture device name.</summary>
    private const string Beta = "beta";

    /// <summary>Second fixture identifier.</summary>
    private const int Second = 2;

    /// <summary>Third fixture identifier.</summary>
    private const int Third = 3;

    /// <summary>Fourth fixture identifier.</summary>
    private const int Fourth = 4;

    /// <summary>Fifth fixture identifier.</summary>
    private const int Fifth = 5;

    /// <summary>Interleaved readers keep their order when one is disposed before completion.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task InterleavedReadersRemainIndependentAsync()
    {
        var fixture = await ServerFixture.OpenAsync();
        var database = fixture.Database;
        var ascending = database.QueryAsync(
            static command => command.CommandText = "SELECT id, device FROM rx_events ORDER BY id ASC",
            null,
            CancellationToken.None);
        var descending = database.QueryAsync(
            static command => command.CommandText = "SELECT id, device FROM rx_events ORDER BY id DESC",
            null,
            CancellationToken.None);

        await using (var reverse = descending.GetAsyncEnumerator())
        {
            await using (var forward = ascending.GetAsyncEnumerator())
            {
                await CheckNextAsync(forward, 1, Alpha);
                var retained = forward.Current;
                await CheckNextAsync(reverse, Fifth, "sensor' OR 1=1 --");
                await CheckNextAsync(forward, Second, Beta);
                await CheckNextAsync(reverse, Fourth, Alpha);
                await Assert.That(Convert.ToInt32(retained[Id], CultureInfo.InvariantCulture)).IsEqualTo(1);
                await Assert.That(retained[Device]).IsEqualTo(Alpha);
            }

            await CheckNextAsync(reverse, Third, "gamma");
            await CheckNextAsync(reverse, Second, Beta);
            await CheckNextAsync(reverse, 1, Alpha);
            await Assert.That(await reverse.MoveNextAsync()).IsFalse();
        }

        var reopened = await database.QueryAsync(
            static command => command.CommandText = "SELECT id FROM rx_events WHERE id = 1",
            null,
            CancellationToken.None).SingleAsync();
        await Assert.That(Convert.ToInt32(reopened[Id], CultureInfo.InvariantCulture)).IsEqualTo(1);
    }

    /// <summary>Advances a reader and checks its current fixture row.</summary>
    /// <param name="cursor">Active independent reader.</param>
    /// <param name="expectedId">Expected identifier.</param>
    /// <param name="expectedDevice">Expected device name.</param>
    /// <returns>Verification completion.</returns>
    private static async Task CheckNextAsync(
        IAsyncEnumerator<IReadOnlyDictionary<string, object?>> cursor,
        int expectedId,
        string expectedDevice)
    {
        await Assert.That(await cursor.MoveNextAsync()).IsTrue();
        await Assert.That(Convert.ToInt32(cursor.Current[Id], CultureInfo.InvariantCulture)).IsEqualTo(expectedId);
        await Assert.That(cursor.Current[Device]).IsEqualTo(expectedDevice);
    }
}
