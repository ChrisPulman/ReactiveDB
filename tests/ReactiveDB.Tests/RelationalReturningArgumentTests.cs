// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;
using System.Data.Common;

namespace ReactiveDB.Tests;

/// <summary>Checks database-level returning batch argument and cancellation guards.</summary>
public sealed class RelationalReturningArgumentTests
{
    /// <summary>Input used to exercise validation without enumerating rows.</summary>
    private static readonly int[] Rows = [1];

    /// <summary>Rejects null inputs synchronously before obtaining a connection.</summary>
    /// <returns>Asynchronous test completion.</returns>
    [Test]
    public async Task NullArgumentsThrowSynchronously()
    {
        var calls = 0;
        var database = new RelationalDatabase(() =>
        {
            calls++;
            return new RecordingConnection();
        });
        var rows = Rows.ToAsyncEnumerable();
        await Assert.That(() =>
        {
            _ = database.ExecuteReturningBatchAsync(null!, rows, Bind, Receive, CancellationToken.None);
        }).Throws<ArgumentNullException>();
        await Assert.That(() =>
        {
            _ = database.ExecuteReturningBatchAsync<int>(Configure, null!, Bind, Receive, CancellationToken.None);
        }).Throws<ArgumentNullException>();
        await Assert.That(() =>
        {
            _ = database.ExecuteReturningBatchAsync(Configure, rows, null!, Receive, CancellationToken.None);
        }).Throws<ArgumentNullException>();
        await Assert.That(() =>
        {
            _ = database.ExecuteReturningBatchAsync(Configure, rows, Bind, null!, CancellationToken.None);
        }).Throws<ArgumentNullException>();
        await Assert.That(calls).IsEqualTo(0);
    }

    /// <summary>A pre-canceled batch never invokes the connection factory.</summary>
    /// <returns>Asynchronous test completion.</returns>
    [Test]
    public async Task PreCanceledBatchDoesNotOpenConnection()
    {
        var calls = 0;
        var database = new RelationalDatabase(() =>
        {
            calls++;
            return new RecordingConnection();
        });
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        await Assert.That(() => database.ExecuteReturningBatchAsync(
            Configure,
            Rows.ToAsyncEnumerable(),
            Bind,
            Receive,
            cancellation.Token)).Throws<OperationCanceledException>();
        await Assert.That(calls).IsEqualTo(0);
    }

    /// <summary>Configures a recording-provider command.</summary>
    /// <param name="command">Command to configure.</param>
    private static void Configure(DbCommand command) => command.CommandText = "insert";

    /// <summary>Accepts one input row for the guard tests.</summary>
    /// <param name="parameters">Command parameters.</param>
    /// <param name="row">Current input.</param>
    /// <exception cref="InvalidOperationException">Binding is not expected in these tests.</exception>
    private static void Bind(DbParameterCollection parameters, int row) => throw new InvalidOperationException("Binding must not run.");

    /// <summary>Accepts a returned row for the guard tests.</summary>
    /// <param name="row">Current input.</param>
    /// <param name="record">Current returned record.</param>
    /// <exception cref="InvalidOperationException">Receiving is not expected in these tests.</exception>
    private static void Receive(int row, IDataRecord record) => throw new InvalidOperationException("Receiving must not run.");
}
