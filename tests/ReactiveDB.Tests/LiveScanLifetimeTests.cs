// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks ownership and cancellation of typed and dictionary live scans.</summary>
public sealed class LiveScanLifetimeTests
{
    /// <summary>Scanned provider table.</summary>
    private const string TableName = "items";

    /// <summary>Scanned provider schema.</summary>
    private const string SchemaName = "main";

    /// <summary>Second provider identifier.</summary>
    private const int SecondId = 2;

    /// <summary>Early consumer exit closes the provider reader, command and connection.</summary>
    /// <param name="typed">Whether to use a typed projector.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task EarlyBreakDisposesOwnedResources(bool typed)
    {
        var connection = CreateConnection();
        var database = new RelationalDatabase(() => connection);
        await foreach (var row in Scan(database, typed, CancellationToken.None))
        {
            await Assert.That(row).IsNotNull();
            if (row is not null)
            {
                break;
            }
        }

        await VerifyDisposed(connection);
    }

    /// <summary>Cancellation between rows closes every owned provider object.</summary>
    /// <param name="typed">Whether to use a typed projector.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task CancellationDuringRowsDisposesResources(bool typed)
    {
        var connection = CreateConnection();
        var database = new RelationalDatabase(() => connection);
        using var cancellation = new CancellationTokenSource();
        await using (var cursor = Scan(database, typed, cancellation.Token).GetAsyncEnumerator())
        {
            await Assert.That(await cursor.MoveNextAsync()).IsTrue();
            await cancellation.CancelAsync();
            await Assert.That(async () => await cursor.MoveNextAsync()).Throws<OperationCanceledException>();
        }

        await VerifyDisposed(connection);
    }

    /// <summary>Precancelled scans never acquire a provider connection.</summary>
    /// <param name="typed">Whether to use a typed projector.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task CancellationBeforeRowsAvoidsAcquisition(bool typed)
    {
        var acquired = false;
        var database = new RelationalDatabase(() =>
        {
            acquired = true;
            return CreateConnection();
        });
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        await Assert.That(async () => await Scan(database, typed, cancellation.Token).ToArrayAsync()).Throws<OperationCanceledException>();
        await Assert.That(acquired).IsFalse();
    }

    /// <summary>A failing typed projector releases the reader and command before surfacing its error.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ProjectorFailureDisposesResources()
    {
        var connection = CreateConnection();
        var database = new RelationalDatabase(() => connection);
        await Assert.That(async () => await SqliteLive.ScanAsync<int>(
            database,
            TableName,
            SchemaName,
            new(),
            static _ => throw new InvalidOperationException("projector failure"),
            CancellationToken.None).ToArrayAsync()).Throws<InvalidOperationException>();
        await VerifyDisposed(connection);
    }

    /// <summary>Checks provider objects after enumeration ends.</summary>
    /// <param name="connection">Recorded provider connection.</param>
    /// <returns>Verification completion.</returns>
    private static async Task VerifyDisposed(RecordingConnection connection)
    {
        await Assert.That(connection.Disposed).IsTrue();
        await Assert.That(connection.Commands.Count).IsEqualTo(1);
        await Assert.That(connection.Commands[0].Disposed).IsTrue();
        await Assert.That(connection.Commands[0].Reader!.IsClosed).IsTrue();
    }

    /// <summary>Creates multiple provider rows.</summary>
    /// <returns>Recorded connection.</returns>
    private static RecordingConnection CreateConnection()
    {
        var connection = new RecordingConnection();
        _ = connection.Results.Columns.Add("id", typeof(int));
        _ = connection.Results.Rows.Add(1);
        _ = connection.Results.Rows.Add(SecondId);
        return connection;
    }

    /// <summary>Exercises either public scan overload through the same consumer.</summary>
    /// <param name="database">Relational database.</param>
    /// <param name="typed">Whether to project typed rows.</param>
    /// <param name="token">Operation cancellation.</param>
    /// <returns>Projected rows.</returns>
    private static async IAsyncEnumerable<object?> Scan(RelationalDatabase database, bool typed, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken token)
    {
        if (typed)
        {
            await foreach (var row in SqliteLive.ScanAsync(database, TableName, SchemaName, new(), static record => record.GetInt32(0), token))
            {
                yield return row;
            }
        }
        else
        {
            await foreach (var row in SqliteLive.ScanAsync(database, TableName, SchemaName, new(), token))
            {
                yield return row;
            }
        }
    }
}
