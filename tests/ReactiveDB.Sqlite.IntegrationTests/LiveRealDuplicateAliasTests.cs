// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks real SQLite result names in relational queries.</summary>
public sealed class LiveRealDuplicateAliasTests
{
    /// <summary>Two columns that differ only by alias case.</summary>
    private const string Duplicate = "SELECT 11 AS \"Value\", 22 AS \"vAlUe\"";

    /// <summary>Dictionary queries reject duplicate names even for an empty result set.</summary>
    /// <param name="empty">Whether the result set has no rows.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task DictionaryRejectsCaseInsensitiveDuplicate(bool empty)
    {
        await using var anchor = await LiveRealFixture.OpenAsync();
        var database = LiveRealFixture.Database(anchor);
        var query = empty
            ? database.QueryAsync(static command => command.CommandText = $"{Duplicate} WHERE 0", null, CancellationToken.None)
            : database.QueryAsync(static command => command.CommandText = Duplicate, null, CancellationToken.None);
        await Assert.That(async () => await query.ToArrayAsync()).Throws<InvalidOperationException>();
    }

    /// <summary>Typed projection can read duplicate aliases by ordinal.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TypedProjectionReadsDuplicateAliases()
    {
        await using var anchor = await LiveRealFixture.OpenAsync();
        var database = LiveRealFixture.Database(anchor);
        var rows = await database.QueryAsync(
            static command => command.CommandText = Duplicate,
            null,
            static record => (record.GetInt64(0), record.GetInt64(1)),
            CancellationToken.None).ToArrayAsync();
        const long first = 11;
        const long second = 22;
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]).IsEqualTo((first, second));
    }

    /// <summary>Valid dictionary aliases are case-insensitive and database null maps to null.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DictionaryLookupIgnoresCase()
    {
        await using var anchor = await LiveRealFixture.OpenAsync();
        var database = LiveRealFixture.Database(anchor);
        var row = await database.QueryAsync(
            static command => command.CommandText = "SELECT 7 AS \"MiXeD\", NULL AS \"Other\"",
            null,
            CancellationToken.None).SingleAsync();
        const long value = 7;
        await Assert.That(row["mixed"]).IsEqualTo(value);
        await Assert.That(row["MIXED"]).IsEqualTo(value);
        await Assert.That(row["other"]).IsNull();
    }
}
