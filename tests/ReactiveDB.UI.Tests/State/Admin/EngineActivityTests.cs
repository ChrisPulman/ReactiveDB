// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Admin;
using ReactiveDB.UI.Data.Native;
using ReactiveDB.UI.State.Admin;

namespace ReactiveDB.UI.Tests.State.Admin;

/// <summary>Checks the counters of the engine.</summary>
public sealed class EngineActivityTests
{
    /// <summary>Column with the number of queries.</summary>
    private const int Queries = 1;

    /// <summary>Column with the number of returned rows.</summary>
    private const int Rows = 4;

    /// <summary>Column with the number of commits.</summary>
    private const int Commits = 5;

    /// <summary>Rows of the example table.</summary>
    private const int Inserted = 3;

    /// <summary>Statements that change the example.</summary>
    private const int Changes = 2;

    /// <summary>Queries, rows and commits of a real database are counted in the present minute.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CountsRealWork()
    {
        using var activity = new EngineActivity(TimeProvider.System);
        using var directory = new TemporaryDirectory();
        await using var session = await SourceFactory.OpenDatabaseAsync(directory.File("shop.dbrx"), new NativeOpenOptions { Create = true }, CancellationToken.None);
        _ = await session.ExecuteAsync("CREATE TABLE t (a INTEGER); INSERT INTO t VALUES (1), (2), (3);", CancellationToken.None);
        await foreach (var _ in session.Snapshot.QuerySql("SELECT * FROM t", CancellationToken.None))
        {
            // Reading the rows finishes the query.
        }

        var table = activity.Read();
        await Assert.That(Sum(table, Queries)).IsGreaterThanOrEqualTo(1);
        await Assert.That(Sum(table, Rows)).IsGreaterThanOrEqualTo(Inserted);
        await Assert.That(Sum(table, Commits)).IsGreaterThanOrEqualTo(Changes);
        await Assert.That(table.Rows[0].Length).IsEqualTo(table.Columns.Count);
        await Assert.That(table.Columns[Commits].Title).IsEqualTo("Writes to files").Because("Changes of a database in memory are not measured");
    }

    /// <summary>Adds the numbers of a column.</summary>
    /// <param name="table">Table.</param>
    /// <param name="column">Column.</param>
    /// <returns>The sum.</returns>
    private static long Sum(AdminTable table, int column)
    {
        var sum = 0L;
        foreach (var row in table.Rows)
        {
            sum += (long)row[column]!;
        }

        return sum;
    }
}
