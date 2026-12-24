// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;
using System.Data.Common;

namespace ReactiveDB.Tests;

/// <summary>Checks scalar execution validation before provider work.</summary>
public sealed class RelationalScalarArgumentTests
{
    /// <summary>Sample batch source.</summary>
    private static readonly int[] Rows = [1];

    /// <summary>Valid command configuration.</summary>
    private static readonly Action<DbCommand> Configure = static command => command.CommandText = "SELECT 1";

    /// <summary>Valid batch binder.</summary>
    private static readonly Action<DbParameterCollection, int> Bind = static (_, _) => { };

    /// <summary>Valid scalar result callback.</summary>
    private static readonly Action<int, RelationalScalar> Receive = static (_, _) => { };

    /// <summary>A null scalar configuration faults before requesting a database connection.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DatabaseScalarRejectsNullConfigure()
    {
        var calls = 0;
        var database = new RelationalDatabase(() =>
        {
            calls++;
            return new RecordingConnection();
        });
        var failure = await Assert.That(() => { _ = database.ExecuteScalarAsync(null!, null, CancellationToken.None); }).Throws<ArgumentNullException>();
        await Assert.That(failure!.ParamName).IsEqualTo("configure");
        await Assert.That(calls).IsEqualTo(0);
    }

    /// <summary>All batch arguments are validated synchronously before the database connection factory runs.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DatabaseBatchRejectsNullInputs()
    {
        var calls = 0;
        var database = new RelationalDatabase(() =>
        {
            calls++;
            return new RecordingConnection();
        });
        var rows = Rows.ToAsyncEnumerable();
        await Assert.That(() => { _ = database.ExecuteScalarBatchAsync(null!, rows, Bind, Receive, CancellationToken.None); }).Throws<ArgumentNullException>();
        await Assert.That(() => { _ = database.ExecuteScalarBatchAsync(Configure, null!, Bind, Receive, CancellationToken.None); }).Throws<ArgumentNullException>();
        await Assert.That(() => { _ = database.ExecuteScalarBatchAsync(Configure, rows, null!, Receive, CancellationToken.None); }).Throws<ArgumentNullException>();
        await Assert.That(() => { _ = database.ExecuteScalarBatchAsync(Configure, rows, Bind, null!, CancellationToken.None); }).Throws<ArgumentNullException>();
        await Assert.That(calls).IsEqualTo(0);
    }

    /// <summary>A null session scalar configuration faults before any command is created.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SessionScalarRejectsNullConfigure()
    {
        await using var connection = new RecordingConnection();
        var session = new RelationalSession(connection, null);
        var operation = session.ExecuteScalarAsync(null!, null, CancellationToken.None);
        var failure = await Assert.That(async () => await operation).Throws<ArgumentNullException>();
        await Assert.That(failure!.ParamName).IsEqualTo("configure");
        await Assert.That(connection.Commands.Count).IsEqualTo(0);
        await Assert.That(connection.State).IsEqualTo(ConnectionState.Closed);
    }

    /// <summary>Null session batch arguments fault without creating a command or opening the connection.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SessionBatchRejectsNullInputs()
    {
        await using var connection = new RecordingConnection();
        var session = new RelationalSession(connection, null);
        var rows = Rows.ToAsyncEnumerable();
        var missingConfigure = session.ExecuteScalarBatchAsync(null!, rows, Bind, Receive, CancellationToken.None);
        var missingRows = session.ExecuteScalarBatchAsync(Configure, null!, Bind, Receive, CancellationToken.None);
        var missingBind = session.ExecuteScalarBatchAsync(Configure, rows, null!, Receive, CancellationToken.None);
        var missingReceive = session.ExecuteScalarBatchAsync(Configure, rows, Bind, null!, CancellationToken.None);
        await Assert.That(missingReceive.IsFaulted).IsTrue();
        await Assert.That(async () => await missingConfigure).Throws<ArgumentNullException>();
        await Assert.That(async () => await missingRows).Throws<ArgumentNullException>();
        await Assert.That(async () => await missingBind).Throws<ArgumentNullException>();
        await Assert.That(async () => await missingReceive).Throws<ArgumentNullException>();
        await Assert.That(connection.Commands.Count).IsEqualTo(0);
        await Assert.That(connection.State).IsEqualTo(ConnectionState.Closed);
    }
}
