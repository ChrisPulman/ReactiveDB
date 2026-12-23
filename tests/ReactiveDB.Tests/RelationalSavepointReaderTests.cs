// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;

namespace ReactiveDB.Tests;

/// <summary>Checks yielded relational readers respect child savepoint lifetime.</summary>
public sealed class RelationalSavepointReaderTests
{
    /// <summary>The fixture query command.</summary>
    private const string Query = "reader-query";

    /// <summary>The parent reuse command.</summary>
    private const string Parent = "parent-reuse";

    /// <summary>A yielded reader escaping a savepoint restores the child and cannot resume afterward.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LeakedReaderRestoresChildAndExpiresCursor()
    {
        var connection = CreateRows();
        var database = new RelationalDatabase(() => connection);
        await database.TransactionAsync(
            static async (session, token) =>
        {
            IAsyncEnumerator<IReadOnlyDictionary<string, object?>>? escaped = null;
            try
            {
                await Assert.That(async () => await session.SavepointAsync(
                    async (child, childToken) =>
                {
                    escaped = child.QueryAsync(static command => command.CommandText = Query, null, childToken).GetAsyncEnumerator(childToken);
                    await Assert.That(await escaped.MoveNextAsync()).IsTrue();
                    },
                    token)).Throws<InvalidOperationException>();
                await Assert.That(async () => await escaped!.MoveNextAsync()).Throws<InvalidOperationException>();
                _ = await session.ExecuteAsync(static command => command.CommandText = Parent, null, token);
            }
            finally
            {
                if (escaped is not null)
                {
                    await escaped.DisposeAsync();
                }
            }
            },
            CancellationToken.None);
        await Assert.That(connection.LastTransaction!.Committed).IsTrue();
        await Assert.That(connection.LastTransaction.RolledBack).IsFalse();
        var restored = false;
        foreach (var entry in connection.Events)
        {
            restored |= entry.StartsWith("Restore:", StringComparison.Ordinal);
        }

        await Assert.That(restored).IsTrue();
    }

    /// <summary>Disposing a partial child reader permits successful release and independent parent queries.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DisposedChildReaderPermitsParentReuse()
    {
        var connection = CreateRows();
        var database = new RelationalDatabase(() => connection);
        await database.TransactionAsync(
            static async (session, token) =>
        {
            await session.SavepointAsync(
                static async (child, childToken) =>
            {
                await using var cursor = child.QueryAsync(static command => command.CommandText = Query, null, childToken).GetAsyncEnumerator(childToken);
                await Assert.That(await cursor.MoveNextAsync()).IsTrue();
                },
                token);
            var rows = await session.QueryAsync(static command => command.CommandText = Parent, null, token).ToArrayAsync(token);
            const int count = 2;
            await Assert.That(rows.Length).IsEqualTo(count);
            },
            CancellationToken.None);
        await Assert.That(connection.LastTransaction!.Committed).IsTrue();
        foreach (var command in connection.Commands)
        {
            await Assert.That(command.Disposed).IsTrue();
            if (command.Reader is { } reader)
            {
                await Assert.That(reader.IsClosed).IsTrue();
            }
        }
    }

    /// <summary>Creates provider rows for a partially consumed reader.</summary>
    /// <returns>The recording provider connection.</returns>
    private static RecordingConnection CreateRows()
    {
        var table = new DataTable();
        _ = table.Columns.Add("value", typeof(int));
        _ = table.Rows.Add(1);
        const int second = 2;
        _ = table.Rows.Add(second);
        return new RecordingConnection { Results = table };
    }
}
