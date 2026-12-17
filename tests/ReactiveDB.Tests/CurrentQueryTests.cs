// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies original statement introspection.</summary>
public sealed class CurrentQueryTests
{
    /// <summary>Preserves quoted tokens, whitespace and nested scopes.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task OriginalStatement()
    {
        const string sql = " WITH q AS (SELECT current_query() AS v, 'it''s current_query()' AS token) SELECT v, current_query() AS outer_text, token FROM q";
        var rows = new Database().Current.QuerySql(sql, CancellationToken.None);
        var row = await rows.SingleAsync();
        await Assert.That(row["v"]).IsEqualTo(sql);
        await Assert.That(row["outer_text"]).IsEqualTo(sql);
        await Assert.That(row["token"]).IsEqualTo("it's current_query()");
        await Assert.That((await rows.SingleAsync())["v"]).IsEqualTo(sql);
    }

    /// <summary>Resolves a standalone function.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Standalone()
    {
        const string sql = "SELECT CURRENT_QUERY() AS v";
        await Assert.That((await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync())["v"]).IsEqualTo(sql);
    }
}
