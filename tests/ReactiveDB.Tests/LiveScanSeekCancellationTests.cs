// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks seek-page cancellation and provider cleanup with saved bounds.</summary>
public sealed class LiveScanSeekCancellationTests
{
    /// <summary>First page's saved boundary.</summary>
    private const int FirstId = 10;

    /// <summary>First row after the saved boundary.</summary>
    private const int NextId = 20;

    /// <summary>Following provider row.</summary>
    private const int LastId = 30;

    /// <summary>Provider column name.</summary>
    private const string IdColumn = "id";

    /// <summary>Cancelled next pages do not acquire a connection, and retrying the saved bound remains usable.</summary>
    /// <param name="typed">Whether to use the typed scan overload.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task SavedBoundSurvivesCancellationBetweenAndDuringPages(bool typed)
    {
        var connections = new List<RecordingConnection>();
        var database = new RelationalDatabase(() =>
        {
            var connection = new RecordingConnection();
            _ = connection.Results.Columns.Add(IdColumn, typeof(int));
            _ = connection.Results.Rows.Add(connections.Count == 0 ? FirstId : NextId);
            _ = connection.Results.Rows.Add(LastId);
            connections.Add(connection);
            return connection;
        });
        var firstPage = new RelationalScan { OrderBy = [new(IdColumn, false)], Limit = 1 };
        int saved;
        await using (var cursor = Scan(database, firstPage, typed, CancellationToken.None).GetAsyncEnumerator())
        {
            await Assert.That(await cursor.MoveNextAsync()).IsTrue();
            saved = cursor.Current;
        }

        await VerifyDisposed(connections[0]);
        var nextPage = firstPage with { After = [saved] };
        using var before = new CancellationTokenSource();
        await before.CancelAsync();
        await Assert.That(async () => await Scan(database, nextPage, typed, before.Token).ToArrayAsync()).Throws<OperationCanceledException>();
        await Assert.That(connections.Count).IsEqualTo(1);
        using var during = new CancellationTokenSource();
        await using (var cursor = Scan(database, nextPage, typed, during.Token).GetAsyncEnumerator())
        {
            await Assert.That(await cursor.MoveNextAsync()).IsTrue();
            await Assert.That(cursor.Current).IsEqualTo(NextId);
            await during.CancelAsync();
            await Assert.That(async () => await cursor.MoveNextAsync()).Throws<OperationCanceledException>();
        }

        await VerifyDisposed(connections[1]);
        var parameter = connections[1].Commands[0].Parameters["@after0"];
        await Assert.That(parameter.Value).IsEqualTo(saved);
        await Assert.That(nextPage.After![0]).IsEqualTo(FirstId);
    }

    /// <summary>Checks owned provider resources after a page ends.</summary>
    /// <param name="connection">Recorded connection.</param>
    /// <returns>Verification completion.</returns>
    private static async Task VerifyDisposed(RecordingConnection connection)
    {
        await Assert.That(connection.Disposed).IsTrue();
        await Assert.That(connection.Commands[0].Disposed).IsTrue();
        await Assert.That(connection.Commands[0].Reader!.IsClosed).IsTrue();
    }

    /// <summary>Adapts both scan overloads to comparable integer identifiers.</summary>
    /// <param name="database">Provider database.</param>
    /// <param name="options">Seek page declaration.</param>
    /// <param name="typed">Whether to use a projector.</param>
    /// <param name="token">Cancellation.</param>
    /// <returns>Identifiers.</returns>
    private static async IAsyncEnumerable<int> Scan(RelationalDatabase database, RelationalScan options, bool typed, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken token)
    {
        if (typed)
        {
            await foreach (var value in SqliteLive.ScanAsync(database, "items", "main", options, static row => row.GetInt32(0), token))
            {
                yield return value;
            }
        }
        else
        {
            await foreach (var row in SqliteLive.ScanAsync(database, "items", "main", options, token))
            {
                yield return (int)row[IdColumn]!;
            }
        }
    }
}
