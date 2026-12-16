// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveUI.Primitives;

namespace ReactiveDB.Tests;

/// <summary>Checks typed and SQL stream lifetimes.</summary>
public sealed class UnpivotStreamTests
{
    /// <summary>Replays typed signals without retaining the caller's array.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Measurements()
    {
        using var query = new CancellationTokenSource();
        using var consumer = new CancellationTokenSource();
        (string Name, Func<int, int?> Read)[] columns = [("min", static _ => null), ("max", static n => n)];
        var input = Enumerable.Range(1, 1).ToAsyncEnumerable();
        var signal = input.Unpivot(static n => n, columns, false, query.Token).ToSignal(consumer.Token);
        var withNulls = input.Unpivot(static n => n, columns, true, query.Token);
        columns[1] = columns[0];
        var rows = await signal.CollectArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]).IsEqualTo((1, "max", (int?)1));
        await Assert.That((await signal.CollectArrayAsync())[0]).IsEqualTo(rows[0]);
        var first = await withNulls.FirstAsync(consumer.Token);
        await Assert.That(first.Value).IsNull();
    }

    /// <summary>Stops before a second tuple evaluates an invalid expression.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FirstOnly()
    {
        const string sql = "UNPIVOT (VALUES (1,0)) t(a,b) ON a, 1 / b";
        using var producer = new CancellationTokenSource();
        using var consumer = new CancellationTokenSource();
        var row = await new Database().Current.QuerySql(sql, producer.Token).FirstAsync(consumer.Token);
        await Assert.That(row["value"]).IsEqualTo(1);
    }
}
