// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks validation and cancellation of live SQLite catalog access.</summary>
public sealed class SqliteAccessLiveFailureTests
{
    /// <summary>Index discovery operation.</summary>
    private const string Indexes = "indexes";

    /// <summary>Index column discovery operation.</summary>
    private const string IndexColumns = "index columns";

    /// <summary>Foreign key discovery operation.</summary>
    private const string ForeignKeys = "foreign keys";

    /// <summary>A valid literal object name.</summary>
    private const string Name = "items";

    /// <summary>A valid SQLite schema.</summary>
    private const string Schema = "main";

    /// <summary>An identifier containing a string terminator.</summary>
    private const string Invalid = "bad\0name";

    /// <summary>Rejects invalid arguments synchronously without issuing a command.</summary>
    /// <param name="operation">Catalog operation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(Indexes)]
    [Arguments(IndexColumns)]
    [Arguments(ForeignKeys)]
    public async Task InvalidArguments(string operation)
    {
        var connection = new RecordingConnection();
        var database = SqliteLive.Connect(() => connection);
        await Assert.That(() => Query(operation, null!, Name, Schema, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(() => Query(operation, database, null!, Schema, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(() => Query(operation, database, string.Empty, Schema, CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(() => Query(operation, database, Invalid, Schema, CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(() => Query(operation, database, Name, null!, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(() => Query(operation, database, Name, string.Empty, CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(() => Query(operation, database, Name, Invalid, CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(connection.Commands.Count).IsEqualTo(0);
    }

    /// <summary>Honors cancellation supplied to the operation or to enumeration.</summary>
    /// <param name="operation">Catalog operation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(Indexes)]
    [Arguments(IndexColumns)]
    [Arguments(ForeignKeys)]
    public async Task Cancellation(string operation)
    {
        var database = SqliteLive.Connect(static () => new RecordingConnection());
        using var canceled = new CancellationTokenSource();
        await canceled.CancelAsync();
        await Assert.That(async () => await Query(operation, database, Name, Schema, canceled.Token).ToArrayAsync()).Throws<OperationCanceledException>();
        await Assert.That(async () => await Query(operation, database, Name, Schema, CancellationToken.None).ToArrayAsync(canceled.Token)).Throws<OperationCanceledException>();
    }

    /// <summary>Dispatches to the selected catalog operation.</summary>
    /// <param name="operation">Catalog operation.</param>
    /// <param name="database">Live database.</param>
    /// <param name="name">Literal object name.</param>
    /// <param name="schema">SQLite schema.</param>
    /// <param name="cancellationToken">Operation cancellation.</param>
    /// <returns>Catalog rows.</returns>
    private static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Query(
        string operation,
        RelationalDatabase database,
        string name,
        string schema,
        CancellationToken cancellationToken) => operation switch
    {
        Indexes => SqliteLive.IndexesAsync(database, name, schema, cancellationToken),
        IndexColumns => SqliteLive.IndexColumnsAsync(database, name, schema, cancellationToken),
        _ => SqliteLive.ForeignKeysAsync(database, name, schema, cancellationToken),
    };
}
