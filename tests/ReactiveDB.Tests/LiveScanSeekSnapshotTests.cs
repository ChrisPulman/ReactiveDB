// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;

namespace ReactiveDB.Tests;

/// <summary>Checks keyset scan option snapshots across deferred and repeated enumeration.</summary>
public sealed class LiveScanSeekSnapshotTests
{
    /// <summary>Sort and result column.</summary>
    private const string Id = "id";

    /// <summary>Initial lower bound.</summary>
    private const int FirstBound = 5;

    /// <summary>Initial upper bound.</summary>
    private const int LastBound = 20;

    /// <summary>Provider result value.</summary>
    private const int Result = 7;

    /// <summary>Maximum returned rows.</summary>
    private const long Limit = 9;

    /// <summary>Both overloads retain the original key bounds and ordering on every enumeration.</summary>
    /// <param name="projected">Whether to use typed projection.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Scan_SnapshotsKeysetOptionsBeforeEnumeration(bool projected)
    {
        List<RecordingConnection> connections = [];
        var database = SqliteLive.Connect(() =>
        {
            var connection = CreateConnection();
            connections.Add(connection);
            return connection;
        });
        List<object?> after = [FirstBound];
        List<object?> before = [LastBound];
        List<RelationalOrder> order = [new(Id, false)];
        var options = new RelationalScan { After = after, Before = before, OrderBy = order, Limit = Limit };
        var plain = projected ? null : SqliteLive.ScanAsync(database, "items", "main", options, CancellationToken.None);
        var typed = projected ? SqliteLive.ScanAsync(database, "items", "main", options, static record => record.GetInt32(0), CancellationToken.None) : null;
        after[0] = null;
        before[0] = "changed";
        order[0] = new("other", true);
        await Assert.That(connections.Count).IsEqualTo(0);
        if (projected)
        {
            await ReadTwiceAsync(typed!, static value => value, after, before, order);
        }
        else
        {
            await ReadTwiceAsync(plain!, static row => row[Id], after, before, order);
        }

        const int expectedConnections = 2;
        await Assert.That(connections.Count).IsEqualTo(expectedConnections);
        foreach (var connection in connections)
        {
            const string sql = "SELECT * FROM \"main\".\"items\" WHERE (\"main\".\"items\".\"id\" > @after0) "
                + "AND (\"main\".\"items\".\"id\" < @before0 OR \"main\".\"items\".\"id\" IS NULL) "
                + "ORDER BY \"main\".\"items\".\"id\" ASC LIMIT @limit";
            var command = connection.Commands[0];
            await Assert.That(command.CommandText).IsEqualTo(sql);
            const int parameterCount = 3;
            await Assert.That(command.Parameters.Count).IsEqualTo(parameterCount);
            await Assert.That(command.Parameters["@after0"].Value).IsEqualTo(FirstBound);
            await Assert.That(command.Parameters["@before0"].Value).IsEqualTo(LastBound);
            await Assert.That(command.Parameters["@limit"].Value).IsEqualTo(Limit);
            await Assert.That(connection.Disposed).IsTrue();
        }
    }

    /// <summary>Enumerates once, mutates all original lists again, then enumerates the same query.</summary>
    /// <typeparam name="T">Projection result type.</typeparam>
    /// <param name="query">Deferred scan.</param>
    /// <param name="select">Extracts the recorded fixture value.</param>
    /// <param name="after">Mutable lower bound.</param>
    /// <param name="before">Mutable upper bound.</param>
    /// <param name="order">Mutable sort keys.</param>
    /// <returns>Test completion.</returns>
    private static async Task ReadTwiceAsync<T>(IAsyncEnumerable<T> query, Func<T, object?> select, List<object?> after, List<object?> before, List<RelationalOrder> order)
    {
        var first = await query.ToArrayAsync();
        await Assert.That(first.Length).IsEqualTo(1);
        await Assert.That(select(first[0])).IsEqualTo(Result);
        after.Clear();
        before.Clear();
        order.Clear();
        var second = await query.ToArrayAsync();
        await Assert.That(second.Length).IsEqualTo(1);
        await Assert.That(select(second[0])).IsEqualTo(Result);
    }

    /// <summary>Creates a fresh provider connection containing one row.</summary>
    /// <returns>Independent recording connection.</returns>
    private static RecordingConnection CreateConnection()
    {
        var table = new DataTable();
        _ = table.Columns.Add(Id, typeof(int));
        _ = table.Rows.Add(Result);
        return new RecordingConnection { Results = table };
    }
}
