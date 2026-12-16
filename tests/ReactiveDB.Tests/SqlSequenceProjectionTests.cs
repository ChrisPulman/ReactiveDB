// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveUI.Primitives;

namespace ReactiveDB.Tests;

/// <summary>Exercises sequence expressions in SQL projections.</summary>
public sealed class SqlSequenceProjectionTests
{
    /// <summary>Counter creation statement.</summary>
    private const string Create = "CREATE SEQUENCE s";

    /// <summary>Generated value output.</summary>
    private const string Id = "id";

    /// <summary>Current sequence value output.</summary>
    private const string Current = "current_id";

    /// <summary>First number after one.</summary>
    private const long Two = 2;

    /// <summary>Second number after one.</summary>
    private const long Three = 3;

    /// <summary>Third number after one.</summary>
    private const long Four = 4;

    /// <summary>Fourth number after one.</summary>
    private const long Five = 5;

    /// <summary>Filtering and limits allocate only projected values on each subscription.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FilteredProjectionIsCold()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync(Create, CancellationToken.None);
        var signal = database.ExecuteReturningSignal(
            "SELECT nextval('s') AS id, currval('s') AS current_id, i FROM range(5) t(i) WHERE i > 1 LIMIT 2");
        var first = await signal.CollectArrayAsync();
        const int count = 2;
        await Assert.That(first.Length).IsEqualTo(count);
        await Assert.That(first[0][Id]).IsEqualTo(1L);
        await Assert.That(first[0][Current]).IsEqualTo(1L);
        await Assert.That(first[0]["i"]).IsEqualTo(Two);
        await Assert.That(first[1][Id]).IsEqualTo(Two);
        await Assert.That(first[1][Current]).IsEqualTo(Two);
        await Assert.That(first[1]["i"]).IsEqualTo(Three);
        var second = await signal.CollectArrayAsync();
        await Assert.That(second[0][Id]).IsEqualTo(Three);
        await Assert.That(second[1][Id]).IsEqualTo(Four);
        await Assert.That(second[1][Current]).IsEqualTo(Four);
    }

    /// <summary>Evaluates sequence calls inside arithmetic and casts in projection order.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ArithmeticAndMultipleCalls()
    {
        var database = new Database();
        var token = CancellationToken.None;
        _ = await database.ExecuteSqlAsync(Create, token);
        var rows = await database.ExecuteReturningAsync(
            "SELECT CAST(nextval('s') + 1 AS BIGINT) AS incremented, nextval('s') AS id, currval('s') * 2 AS doubled",
            token);
        await Assert.That(rows[0]["incremented"]).IsEqualTo(Two);
        await Assert.That(rows[0][Id]).IsEqualTo(Two);
        await Assert.That(rows[0]["doubled"]).IsEqualTo(Four);
    }

    /// <summary>Sorting by a generated alias evaluates each source row only once.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SortGeneratedValuesOnce()
    {
        var database = new Database();
        var token = CancellationToken.None;
        _ = await database.ExecuteSqlAsync(Create, token);
        var rows = await database.ExecuteReturningAsync(
            "SELECT nextval('s') AS id FROM range(5) t(i) ORDER BY id DESC LIMIT 2",
            token);
        const int count = 2;
        await Assert.That(rows.Count).IsEqualTo(count);
        await Assert.That(rows[0][Id]).IsEqualTo(Five);
        await Assert.That(rows[1][Id]).IsEqualTo(Four);
        var current = await database.Current.QuerySql("SELECT currval('s') AS current_id", token).ToArrayAsync();
        await Assert.That(current[0][Current]).IsEqualTo(Five);
    }

    /// <summary>A snapshot reads its own sequence state and rejects advancement.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SnapshotProjection()
    {
        var database = new Database();
        var token = CancellationToken.None;
        _ = await database.ExecuteSqlAsync(Create, token);
        _ = await database.ExecuteReturningAsync("SELECT nextval('s')", token);
        var snapshot = database.Current;
        _ = await database.ExecuteReturningAsync("SELECT nextval('s')", token);
        var rows = await snapshot.QuerySql("SELECT currval('s') AS current_id, i FROM range(2) t(i)", token).ToArrayAsync();
        const int count = 2;
        await Assert.That(rows.Length).IsEqualTo(count);
        await Assert.That(rows[0][Current]).IsEqualTo(1L);
        await Assert.That(rows[1][Current]).IsEqualTo(1L);
        await Assert.That(async () => await snapshot.QuerySql("SELECT nextval('s') AS id, i FROM range(2) t(i)", token).ToArrayAsync())
            .Throws<InvalidOperationException>();
    }
}
