// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Combined JSON structure aggregation.</summary>
public sealed class JsonGroupStructureTests
{
    /// <summary>Checks nested merging and filtered empty groups.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Structure()
    {
        var rows = await new Database().Current.QuerySql(
            "SELECT json_group_structure(v) AS s, json_group_structure(v) FILTER (WHERE FALSE) AS e FROM "
            + "(VALUES ('{\"a\":[1],\"o\":{\"x\":true}}'),('{\"a\":[2.5],\"o\":{\"y\":null}}'),(NULL)) t(v)",
            CancellationToken.None).ToArrayAsync();
        await Assert.That(rows[0]["s"]).IsEqualTo("{\"a\":[\"DOUBLE\"],\"o\":{\"x\":\"BOOLEAN\",\"y\":\"NULL\"}}");
        await Assert.That(rows[0]["e"]).IsNull();
    }

    /// <summary>Checks independent groups and JSON nulls.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Groups()
    {
        var rows = await new Database().Current.QuerySql(
            "SELECT k, json_group_structure(v) AS s FROM "
            + "(VALUES (1,'null'),(1,'[true]'),(2,'{\"x\":1}')) t(k,v) GROUP BY k ORDER BY k",
            CancellationToken.None).ToArrayAsync();
        await Assert.That(rows[0]["s"]).IsEqualTo("[\"BOOLEAN\"]");
        await Assert.That(rows[1]["s"]).IsEqualTo("{\"x\":\"UBIGINT\"}");
    }
}
