// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks cancellation and provider resource ownership for SQLite diagnostics.</summary>
public sealed class SqliteDiagnosticsCancellationTests
{
    /// <summary>Integrity check selector.</summary>
    private const string Integrity = "integrity";

    /// <summary>Quick check selector.</summary>
    private const string Quick = "quick";

    /// <summary>Storage check selector.</summary>
    private const string Storage = "storage";

    /// <summary>Explain check selector.</summary>
    private const string Explain = "explain";

    /// <summary>Maximum diagnostic messages.</summary>
    private const int MaximumErrors = 4;

    /// <summary>Disposing an unfinished enumeration releases the reader, command and connection.</summary>
    /// <param name="operation">Diagnostic operation.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(Integrity)]
    [Arguments(Quick)]
    [Arguments(Explain)]
    public async Task EarlyDisposalReleasesResources(string operation)
    {
        var connection = CreateConnection();
        var database = SqliteLive.Connect(() => connection);
        await using (var cursor = Query(database, operation, CancellationToken.None).GetAsyncEnumerator())
        {
            await Assert.That(await cursor.MoveNextAsync()).IsTrue();
            await Assert.That(connection.Disposed).IsFalse();
            await Assert.That(connection.Commands[0].Reader!.IsClosed).IsFalse();
        }

        await VerifyDisposed(connection);
    }

    /// <summary>Cancellation between rows unwinds all provider resources.</summary>
    /// <param name="operation">Diagnostic operation.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(Integrity)]
    [Arguments(Quick)]
    [Arguments(Explain)]
    public async Task CancellationBetweenRowsReleasesResources(string operation)
    {
        var connection = CreateConnection();
        var database = SqliteLive.Connect(() => connection);
        using var cancellation = new CancellationTokenSource();
        await using (var cursor = Query(database, operation, cancellation.Token).GetAsyncEnumerator())
        {
            await Assert.That(await cursor.MoveNextAsync()).IsTrue();
            await cancellation.CancelAsync();
            await Assert.That(async () => await cursor.MoveNextAsync()).Throws<OperationCanceledException>();
        }

        await VerifyDisposed(connection);
    }

    /// <summary>Cancellation before enumeration avoids acquiring a connection.</summary>
    /// <param name="operation">Diagnostic operation.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(Integrity)]
    [Arguments(Quick)]
    [Arguments(Storage)]
    [Arguments(Explain)]
    public async Task PrecancelledEnumerationAvoidsAcquisition(string operation)
    {
        var acquired = false;
        var database = SqliteLive.Connect(() =>
        {
            acquired = true;
            return CreateConnection();
        });
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        await Assert.That(async () => await Query(database, operation, cancellation.Token).ToArrayAsync()).Throws<OperationCanceledException>();
        await Assert.That(acquired).IsFalse();
    }

    /// <summary>Creates a provider result with more than one row.</summary>
    /// <returns>A recording connection.</returns>
    private static RecordingConnection CreateConnection()
    {
        var connection = new RecordingConnection();
        _ = connection.Results.Columns.Add("message", typeof(string));
        _ = connection.Results.Rows.Add("first");
        _ = connection.Results.Rows.Add("second");
        return connection;
    }

    /// <summary>Dispatches a diagnostic stream.</summary>
    /// <param name="database">Provider database.</param>
    /// <param name="operation">Diagnostic operation.</param>
    /// <param name="token">Operation cancellation.</param>
    /// <returns>Diagnostic rows.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The diagnostic selector is invalid.</exception>
    private static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Query(RelationalDatabase database, string operation, CancellationToken token) => operation switch
    {
        Integrity => SqliteLive.IntegrityCheckAsync(database, "main", MaximumErrors, token),
        Quick => SqliteLive.QuickCheckAsync(database, "main", MaximumErrors, token),
        Storage => SqliteLive.StorageAsync(database, "main", token),
        Explain => SqliteLive.ExplainScanAsync(database, "items", "main", new(), token),
        _ => throw new ArgumentOutOfRangeException(nameof(operation)),
    };

    /// <summary>Verifies all provider objects were released.</summary>
    /// <param name="connection">Recorded connection.</param>
    /// <returns>Verification completion.</returns>
    private static async Task VerifyDisposed(RecordingConnection connection)
    {
        await Assert.That(connection.Disposed).IsTrue();
        await Assert.That(connection.Commands.Count).IsEqualTo(1);
        await Assert.That(connection.Commands[0].Disposed).IsTrue();
        await Assert.That(connection.Commands[0].Reader!.IsClosed).IsTrue();
    }
}
