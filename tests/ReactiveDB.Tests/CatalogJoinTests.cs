// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises joins resolved through the database catalog.</summary>
public sealed class CatalogJoinTests
{
    /// <summary>Length of a partial outer join.</summary>
    private const int Two = 2;

    /// <summary>Length of the full outer join.</summary>
    private const int Three = 3;

    /// <summary>Checks join cardinality and wildcard projections.</summary>
    /// <param name="kind">Join modifier.</param>
    /// <param name="count">Expected row count.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("", 1)]
    [Arguments("INNER", 1)]
    [Arguments("LEFT", Two)]
    [Arguments("RIGHT", Two)]
    [Arguments("FULL", Three)]
    [Arguments("SEMI", 1)]
    [Arguments("ANTI", 1)]
    public async Task JoinTypes(string kind, int count)
    {
        var snapshot = await PrepareAsync();
        var rows = snapshot.QuerySql($"SELECT * FROM a {kind} JOIN b USING (ID)", CancellationToken.None);
        await Assert.That(await rows.CountAsync()).IsEqualTo(count);
    }

    /// <summary>Verifies shared keys, null extension and grouping over a join.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task JoinedColumns()
    {
        var snapshot = await PrepareAsync();
        var output = await snapshot.QuerySql("SELECT id, x, y FROM a FULL JOIN b USING (id) ORDER BY id", CancellationToken.None).ToArrayAsync();
        await Assert.That(output[0]["y"]).IsNull();
        await Assert.That(output[1]["x"]).IsEqualTo(Two);
        await Assert.That(output[Two]["x"]).IsNull();
        await Assert.That(output[Two]["id"]).IsEqualTo(Three);
        var result = await snapshot.QuerySql("SELECT COUNT(y) AS n FROM a LEFT JOIN b USING (id)", CancellationToken.None).SingleAsync();
        await Assert.That(result["n"]).IsEqualTo(1L);
    }

    /// <summary>Rejects missing bindings and collisions before enumeration.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task InvalidBindings()
    {
        var snapshot = await PrepareAsync();
        await Assert.That(() => snapshot.QuerySql("SELECT * FROM a JOIN b USING (x)", CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(() => snapshot.QuerySql("SELECT * FROM a JOIN b USING (y)", CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(() => snapshot.QuerySql("SELECT * FROM a JOIN a USING (id)", CancellationToken.None)).Throws<ArgumentException>();
        var rows = new Table<int, int>(static row => row).ReadAsync();
        var columns = new Dictionary<string, Func<int, object?>>();
        await Assert.That(() => rows.QuerySql("SELECT * FROM a JOIN b USING (id)", columns)).Throws<FormatException>();
    }

    /// <summary>Executes independently bound joins over one immutable catalog concurrently.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ConcurrentBindings()
    {
        const int readers = 32;
        var snapshot = await PrepareAsync();
        var tasks = new Task<int>[readers];
        for (var index = 0; index < tasks.Length; index++)
        {
            tasks[index] = Task.Run(async () => await snapshot.QuerySql("SELECT * FROM a JOIN b USING (id)", CancellationToken.None).CountAsync());
        }

        foreach (var count in await Task.WhenAll(tasks))
        {
            await Assert.That(count).IsEqualTo(1);
        }
    }

    /// <summary>Creates two overlapping inputs in a single atomic operation.</summary>
    /// <returns>The committed database view.</returns>
    private static async Task<DatabaseSnapshot> PrepareAsync()
    {
        var database = new Database();
        var left = new TableDefinition<int, int>("a", static x => x).WithColumn("id", static x => x).WithColumn("x", static x => x);
        var right = new TableDefinition<int, int>("b", static y => y).WithColumn("id", static y => y).WithColumn("y", static y => y);
        _ = await database.WriteAsync(
            async (transaction, token) =>
            {
                _ = await transaction.Create(left).InsertAsync([1, Two], token);
                _ = await transaction.Create(right).InsertAsync([Two, Three], token);
            },
            CancellationToken.None);
        return database.Current;
    }
}
