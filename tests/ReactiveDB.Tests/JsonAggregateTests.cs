// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>JSON aggregate value and empty input semantics.</summary>
public sealed class JsonAggregateTests
{
    /// <summary>Checks ordered input, nulls and duplicate object keys.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Values()
    {
        var rows = await new Database().Current.QuerySql("SELECT json_group_array(v) AS a, json_group_object(k,v) AS o FROM (VALUES ('a',1),('a',NULL)) t(k,v)", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows[0]["a"]).IsEqualTo("[1,null]");
        await Assert.That(rows[0]["o"]).IsEqualTo("{\"a\":1,\"a\":null}");
        const string emptySql = "SELECT json_group_array(v) AS a, json_group_object(k,v) AS o FROM (VALUES ('a',1)) t(k,v) WHERE FALSE";
        var empty = await new Database().Current.QuerySql(emptySql, CancellationToken.None).ToArrayAsync();
        await Assert.That(empty[0]["a"]).IsNull();
        await Assert.That(empty[0]["o"]).IsNull();
    }

    /// <summary>Rejects invalid arguments and unsupported modifiers.</summary>
    /// <param name="expression">Invalid aggregate.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("json_group_object(NULL,1)")]
    [Arguments("json_group_array(1,2)")]
    [Arguments("json_group_object(1)")]
    [Arguments("json_group_array(DISTINCT 1)")]
    [Arguments("json_group_array(1 ORDER BY 1)")]
    [Arguments("json_group_array(1) FILTER (WHERE TRUE)")]
    public async Task Invalid(string expression) =>
        await Assert.That(async () => await new Database().Current.QuerySql($"SELECT {expression}", CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
}
