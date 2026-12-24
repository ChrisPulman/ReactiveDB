// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks metadata scans own provider resources across errors and independent enumerations.</summary>
public sealed class LiveMetadataLifetimeTests
{
    /// <summary>Two metadata rows.</summary>
    private const int RowCount = 2;

    /// <summary>Metadata schema-name field.</summary>
    private const string NameColumn = "schema_name";

    /// <summary>MySQL provider selector.</summary>
    private const int MySqlProvider = 2;

    /// <summary>Provider execution errors propagate without leaking commands or connections.</summary>
    /// <param name="provider">Provider selector.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2)]
    [Arguments(3)]
    public async Task ProviderErrorsDisposeResources(int provider)
    {
        var failure = new InvalidOperationException("metadata provider failure");
        var connection = new RecordingConnection { ExecuteFailure = failure };
        var database = new RelationalDatabase(() => connection);
        var error = await Assert.That(async () => await Schemas(database, provider).ToArrayAsync()).Throws<InvalidOperationException>();
        await Assert.That(error).IsSameReferenceAs(failure);
        await Assert.That(connection.Disposed).IsTrue();
        await Assert.That(connection.Commands.Count).IsEqualTo(1);
        await Assert.That(connection.Commands[0].Disposed).IsTrue();
    }

    /// <summary>Early disposal ends the first query and a repeat enumeration acquires a fresh provider.</summary>
    /// <param name="provider">Provider selector.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2)]
    [Arguments(3)]
    public async Task EarlyDisposalAndRepeatEnumerationAreIndependent(int provider)
    {
        var connections = new List<RecordingConnection>();
        var database = new RelationalDatabase(() =>
        {
            var connection = new RecordingConnection();
            _ = connection.Results.Columns.Add(NameColumn, typeof(string));
            _ = connection.Results.Rows.Add("first");
            _ = connection.Results.Rows.Add("second");
            connections.Add(connection);
            return connection;
        });
        var sequence = Schemas(database, provider);
        await Assert.That(connections.Count).IsEqualTo(0);
        await using (var cursor = sequence.GetAsyncEnumerator())
        {
            await Assert.That(await cursor.MoveNextAsync()).IsTrue();
            await Assert.That(cursor.Current[NameColumn]).IsEqualTo("first");
        }

        await VerifyDisposed(connections[0]);
        var rows = await sequence.ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(RowCount);
        await Assert.That(connections.Count).IsEqualTo(RowCount);
        await Assert.That(rows[1][NameColumn]).IsEqualTo("second");
        await VerifyDisposed(connections[1]);
        await Assert.That(ReferenceEquals(connections[0], connections[1])).IsFalse();
    }

    /// <summary>Checks a finished reader and its command and connection.</summary>
    /// <param name="connection">Provider recording.</param>
    /// <returns>Verification completion.</returns>
    private static async Task VerifyDisposed(RecordingConnection connection)
    {
        await Assert.That(connection.Disposed).IsTrue();
        await Assert.That(connection.Commands[0].Disposed).IsTrue();
        await Assert.That(connection.Commands[0].Reader!.IsClosed).IsTrue();
    }

    /// <summary>Selects the new schema metadata scan for each provider.</summary>
    /// <param name="database">Provider database.</param>
    /// <param name="provider">Provider selector.</param>
    /// <returns>Metadata rows.</returns>
    private static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Schemas(RelationalDatabase database, int provider) => provider switch
    {
        0 => SqliteLive.SchemasAsync(database, CancellationToken.None),
        1 => PostgreSqlLive.SchemasAsync(database, CancellationToken.None),
        MySqlProvider => MySqlLive.SchemasAsync(database, CancellationToken.None),
        _ => SqlServerLive.SchemasAsync(database, CancellationToken.None),
    };
}
