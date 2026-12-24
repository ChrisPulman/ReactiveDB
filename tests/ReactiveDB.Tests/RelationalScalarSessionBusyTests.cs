// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data.Common;

namespace ReactiveDB.Tests;

/// <summary>Checks scalar session exclusivity, callback reentry and scope lifetime.</summary>
public sealed class RelationalScalarSessionBusyTests
{
    /// <summary>Statement used by the recording provider.</summary>
    private const string Statement = "SELECT scalar";

    /// <summary>Value returned by the recording provider.</summary>
    private const int Result = 42;

    /// <summary>One input row for batch operations.</summary>
    private static readonly int[] SingleInput = [1];

    /// <summary>An active reader blocks both scalar methods until it is disposed.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ActiveReaderBlocksScalarOperations()
    {
        var connection = Connection();
        var database = new RelationalDatabase(() => connection);
        await database.TransactionAsync(
            async (session, token) =>
            {
                var configured = false;
                await using (var cursor = session.QueryMultipleAsync(Configure, null, token).GetAsyncEnumerator(token))
                {
                    await Assert.That(await cursor.MoveNextAsync()).IsTrue();
                    await Assert.That(async () => await session.ExecuteScalarAsync(
                        command =>
                        {
                            configured = true;
                            Configure(command);
                        },
                        null,
                        token)).Throws<InvalidOperationException>();
                    await Assert.That(async () => await session.ExecuteScalarBatchAsync(
                        command =>
                        {
                            configured = true;
                            Configure(command);
                        },
                        SingleInput.ToAsyncEnumerable(),
                        static (_, _) => { },
                        static (_, _) => { },
                        token)).Throws<InvalidOperationException>();
                    await Assert.That(configured).IsFalse();
                    await Assert.That(connection.Commands.Count).IsEqualTo(1);
                }

                var scalar = await session.ExecuteScalarAsync(Configure, null, token);
                await Assert.That((int)scalar.Value!).IsEqualTo(Result);
                var received = 0;
                var count = await session.ExecuteScalarBatchAsync(
                    Configure,
                    SingleInput.ToAsyncEnumerable(),
                    static (_, _) => { },
                    (_, value) => received = (int)value.Value!,
                    token);
                await Assert.That(count).IsEqualTo(1L);
                await Assert.That(received).IsEqualTo(Result);
            },
            CancellationToken.None);
        await Assert.That(connection.LastTransaction!.Committed).IsTrue();
    }

    /// <summary>Scalar and batch calls from a receive callback cannot reenter the busy session.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReceiveCallbackCannotReenter()
    {
        var connection = Connection();
        var database = new RelationalDatabase(() => connection);
        await database.TransactionAsync(
            async (session, token) =>
            {
                Task<RelationalScalar>? scalarAttempt = null;
                Task<long>? batchAttempt = null;
                var count = await session.ExecuteScalarBatchAsync(
                    Configure,
                    SingleInput.ToAsyncEnumerable(),
                    static (_, _) => { },
                    (_, _) =>
                    {
                        scalarAttempt = session.ExecuteScalarAsync(Configure, null, token);
                        batchAttempt = session.ExecuteScalarBatchAsync(
                            Configure,
                            SingleInput.ToAsyncEnumerable(),
                            static (_, _) => { },
                            static (_, _) => { },
                            token);
                    },
                    token);
                await Assert.That(count).IsEqualTo(1L);
                await Assert.That(scalarAttempt is not null).IsTrue();
                await Assert.That(batchAttempt is not null).IsTrue();
                await Assert.That(async () => await scalarAttempt!).Throws<InvalidOperationException>();
                await Assert.That(async () => await batchAttempt!).Throws<InvalidOperationException>();
                var after = await session.ExecuteScalarAsync(Configure, null, token);
                await Assert.That((int)after.Value!).IsEqualTo(Result);
            },
            CancellationToken.None);
        await Assert.That(connection.LastTransaction!.Committed).IsTrue();
    }

    /// <summary>Reentry from the single-scalar configure callback is rejected and the outer operation releases its guard.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ConfigureCallbackCannotReenter()
    {
        var connection = Connection();
        var database = new RelationalDatabase(() => connection);
        await database.TransactionAsync(
            async (session, token) =>
            {
                Task<RelationalScalar>? attempt = null;
                var result = await session.ExecuteScalarAsync(
                    command =>
                    {
                        attempt = session.ExecuteScalarAsync(Configure, null, token);
                        Configure(command);
                    },
                    null,
                    token);
                await Assert.That((int)result.Value!).IsEqualTo(Result);
                await Assert.That(attempt is not null).IsTrue();
                await Assert.That(async () => await attempt!).Throws<InvalidOperationException>();
                var after = await session.ExecuteScalarAsync(Configure, null, token);
                await Assert.That((int)after.Value!).IsEqualTo(Result);
            },
            CancellationToken.None);
        await Assert.That(connection.LastTransaction!.Committed).IsTrue();
    }

    /// <summary>Both scalar operations reject an escaped session without configuring or creating a command.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExpiredSessionRejectsScalarOperations()
    {
        var connection = Connection();
        var database = new RelationalDatabase(() => connection);
        RelationalSession? expired = null;
        await database.TransactionAsync(
            (session, _) =>
            {
                expired = session;
                return Task.CompletedTask;
            },
            CancellationToken.None);
        var configured = false;
        void ConfigureExpired(DbCommand command)
        {
            configured = true;
            Configure(command);
        }

        await Assert.That(async () => await expired!.ExecuteScalarAsync(ConfigureExpired, null, CancellationToken.None))
            .Throws<InvalidOperationException>();
        await Assert.That(async () => await expired!.ExecuteScalarBatchAsync(
            ConfigureExpired,
            SingleInput.ToAsyncEnumerable(),
            static (_, _) => { },
            static (_, _) => { },
            CancellationToken.None))
            .Throws<InvalidOperationException>();
        await Assert.That(configured).IsFalse();
        await Assert.That(connection.Commands.Count).IsEqualTo(0);
    }

    /// <summary>Creates one successful scalar result.</summary>
    /// <returns>Recording connection.</returns>
    private static RecordingConnection Connection()
    {
        var connection = new RecordingConnection();
        _ = connection.Results.Columns.Add("value", typeof(int));
        _ = connection.Results.Rows.Add(Result);
        return connection;
    }

    /// <summary>Configures the recording command.</summary>
    /// <param name="command">Provider command.</param>
    private static void Configure(DbCommand command) => command.CommandText = Statement;
}
