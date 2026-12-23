// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks multiple-result scans acquire resources lazily and enumerate independently.</summary>
public sealed class RelationalResultsLazyTests
{
    /// <summary>Number of independent traversals.</summary>
    private const int EnumerationCount = 2;

    /// <summary>Rows across nonempty result sets.</summary>
    private const int ExpectedRows = 4;

    /// <summary>First provider row value.</summary>
    private const int FirstValue = 10;

    /// <summary>Query construction and cursor creation do not acquire connections; each traversal owns a fresh one.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task RepeatedDictionaryEnumerationAcquiresFreshConnectionsLazily()
    {
        var connections = new List<RecordingConnection>();
        var database = new RelationalDatabase(() =>
        {
            var connection = RelationalResultsFixture.Create();
            connections.Add(connection);
            return connection;
        });
        var sequence = database.QueryMultipleAsync(RelationalResultsFixture.Configure, null, CancellationToken.None);
        await Assert.That(connections.Count).IsEqualTo(0);
        await using (var unused = sequence.GetAsyncEnumerator())
        {
            await Assert.That(connections.Count).IsEqualTo(0);
        }

        for (var iteration = 0; iteration < EnumerationCount; iteration++)
        {
            var rows = await sequence.ToArrayAsync();
            await Assert.That(rows.Length).IsEqualTo(ExpectedRows);
            await Assert.That(connections.Count).IsEqualTo(iteration + 1);
            var connection = connections[iteration];
            await Assert.That(connection.Disposed).IsTrue();
            await Assert.That(connection.Commands[0].Disposed).IsTrue();
            await Assert.That(connection.Commands[0].Reader!.IsClosed).IsTrue();
        }

        await Assert.That(ReferenceEquals(connections[0], connections[1])).IsFalse();
    }

    /// <summary>Early typed disposal does not project later rows or sets and closes the command.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task EarlyTypedDisposalDoesNotPrefetchProjection()
    {
        var connection = RelationalResultsFixture.Create();
        var database = new RelationalDatabase(() => connection);
        var projected = 0;
        var sequence = database.QueryMultipleAsync(
            RelationalResultsFixture.Configure,
            null,
            (result, record) =>
            {
                projected++;
                if (result != 0)
                {
                    throw new InvalidOperationException("Later result was prefetched.");
                }

                return record.GetInt32(0);
            },
            CancellationToken.None);
        await Assert.That(projected).IsEqualTo(0);
        await using (var cursor = sequence.GetAsyncEnumerator())
        {
            await Assert.That(projected).IsEqualTo(0);
            await Assert.That(await cursor.MoveNextAsync()).IsTrue();
            await Assert.That(projected).IsEqualTo(1);
            await Assert.That(cursor.Current.ResultIndex).IsEqualTo(0);
            await Assert.That(cursor.Current.RowIndex).IsEqualTo(0L);
            await Assert.That(connection.Commands[0].Reader!.GetInt32(0)).IsEqualTo(FirstValue);
        }

        await Assert.That(projected).IsEqualTo(1);
        await Assert.That(connection.Commands[0].Disposed).IsTrue();
        await Assert.That(connection.Commands[0].Reader!.IsClosed).IsTrue();
        await Assert.That(connection.Disposed).IsTrue();
    }
}
