// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;

namespace ReactiveDB.Tests;

/// <summary>Checks list scalar values through SQL binding.</summary>
public sealed class SqlListTests
{
    /// <summary>Expected test value 3.</summary>
    private const int Three = 3;

    /// <summary>Expected test value 2.</summary>
    private const int Two = 2;

    /// <summary>Expected test value 4.</summary>
    private const int Four = 4;

    /// <summary>Checks extraction, membership, positions and null-aware counts.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExtractsAndSearchesValues()
    {
        var db = new Database();
        const string sql = "SELECT LIST_EXTRACT(LIST_VALUE(1, NULL, 3), -1) AS last, LIST_COUNT(LIST_VALUE(1, NULL, 3)) AS count, "
            + "ARRAY_LENGTH(LIST_PACK(1, NULL, 3)) AS size, LIST_CONTAINS(LIST_VALUE(1, 3), 3) AS found, "
            + "LIST_POSITION(LIST_VALUE(1, 3), 8) AS missing";
        var rows = await db.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows[0]["last"]).IsEqualTo(Three);
        await Assert.That(rows[0]["count"]).IsEqualTo(Two);
        await Assert.That(rows[0]["size"]).IsEqualTo(Three);
        await Assert.That(rows[0]["found"] is true).IsTrue();
        await Assert.That(rows[0]["missing"]).IsEqualTo(0);
    }

    /// <summary>Checks list transformations return independent read-only collections.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ProducesReadOnlyLists()
    {
        var db = new Database();
        const string sql = "SELECT LIST_REVERSE(LIST_CONCAT(LIST_PREPEND(0, LIST_VALUE(1)), LIST_APPEND(LIST_VALUE(2), 3))) AS items";
        var rows = await db.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        var items = (IList)rows[0]["items"]!;
        await Assert.That(items.IsReadOnly).IsTrue();
        await Assert.That(items.Count).IsEqualTo(Four);
        await Assert.That(items[0]).IsEqualTo(Three);
        await Assert.That(items[Three]).IsEqualTo(0);
    }

    /// <summary>Checks null operands and out-of-range indices.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PropagatesNullsAndMissingIndices()
    {
        var db = new Database();
        const string sql = "SELECT ARRAY_EXTRACT(LIST_VALUE(1), 0) AS missing, LIST_ELEMENT(LIST_VALUE(1), 2) AS outside, "
            + "ARRAY_CONTAINS(NULL, 1) AS unknown";
        var rows = await db.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows[0]["missing"]).IsNull();
        await Assert.That(rows[0]["outside"]).IsNull();
        await Assert.That(rows[0]["unknown"]).IsNull();
    }
}
