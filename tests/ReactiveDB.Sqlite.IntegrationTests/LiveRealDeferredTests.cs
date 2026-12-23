// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks deferred live queries against committed changes in a real in-memory provider.</summary>
public sealed class LiveRealDeferredTests
{
    /// <summary>Projected text field.</summary>
    private const string LabelColumn = "label";

    /// <summary>A saved query starts at enumeration time and re-executes after later writes.</summary>
    /// <param name="typed">Whether to use a typed projector.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ReenumerationSeesCommittedInsertUpdateAndDelete(bool typed)
    {
        await using var anchor = await LiveRealFixture.OpenAsync();
        var database = LiveRealFixture.Database(anchor);
        await LiveRealFixture.ExecuteAsync(anchor, static command => command.CommandText =
            "CREATE TABLE items (id INTEGER PRIMARY KEY, label TEXT NOT NULL); INSERT INTO items VALUES (1,'before')");
        var sequence = Labels(database, typed);
        await LiveRealFixture.ExecuteAsync(anchor, static command => command.CommandText = "UPDATE items SET label='first enumeration' WHERE id=1");
        var first = await sequence.ToArrayAsync();
        await Assert.That(first.Length).IsEqualTo(1);
        await Assert.That(first[0]).IsEqualTo("first enumeration");
        await LiveRealFixture.ExecuteAsync(anchor, static command => command.CommandText =
            "UPDATE items SET label='updated' WHERE id=1; INSERT INTO items VALUES (2,'inserted')");
        var second = await sequence.ToArrayAsync();
        const int twoRows = 2;
        await Assert.That(second.Length).IsEqualTo(twoRows);
        await Assert.That(second[0]).IsEqualTo("updated");
        await Assert.That(second[1]).IsEqualTo("inserted");
        await LiveRealFixture.ExecuteAsync(anchor, static command => command.CommandText = "DELETE FROM items WHERE id=1");
        var third = await sequence.ToArrayAsync();
        await Assert.That(third.Length).IsEqualTo(1);
        await Assert.That(third[0]).IsEqualTo("inserted");
    }

    /// <summary>Creates the deferred query without materializing either overload.</summary>
    /// <param name="database">Live provider database.</param>
    /// <param name="typed">Whether to use typed projection.</param>
    /// <returns>Labels in primary-key order.</returns>
    private static IAsyncEnumerable<string> Labels(RelationalDatabase database, bool typed)
    {
        var options = new RelationalScan { Columns = [LabelColumn], OrderBy = [new("id", false)] };
        return typed
            ? SqliteLive.ScanAsync(database, "items", "main", options, static row => row.GetString(0), CancellationToken.None)
            : Project(SqliteLive.ScanAsync(database, "items", "main", options, CancellationToken.None));
    }

    /// <summary>Projects a previously constructed dictionary scan without replacing it on repeat enumeration.</summary>
    /// <param name="source">Saved live scan.</param>
    /// <returns>Labels.</returns>
    private static async IAsyncEnumerable<string> Project(IAsyncEnumerable<IReadOnlyDictionary<string, object?>> source)
    {
        await foreach (var row in source)
        {
            yield return (string)row[LabelColumn]!;
        }
    }
}
