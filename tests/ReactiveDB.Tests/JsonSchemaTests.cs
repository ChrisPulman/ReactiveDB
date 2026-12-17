// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Recursive schema inference.</summary>
public sealed class JsonSchemaTests
{
    /// <summary>Checks reconciled nested shapes.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Shapes()
    {
        await GroupingAssertions.CheckAsync(
            "SELECT json_structure('[{\"a\":1},{\"a\":2.5,\"b\":true}]'), "
            + "json_structure('[1,\"x\"]'), "
            + "json_structure('[]'), "
            + "json_structure(NULL)",
            [["[{\"a\":\"DOUBLE\",\"b\":\"BOOLEAN\"}]", "[\"JSON\"]", "[\"NULL\"]", null]]);
        await GroupingAssertions.CheckAsync(
            "SELECT json_structure('[null,-1,2]'), "
            + "json_structure('[[1],[null,2]]'), "
            + "json_structure('[{},[]]'), "
            + "json_structure('[false,true]'), "
            + "json_structure('[\"a\",\"b\"]'), "
            + "json_structure('[1,null]'), "
            + "json_structure('18446744073709551615')",
            [["[\"BIGINT\"]", "[[\"UBIGINT\"]]", "[\"JSON\"]", "[\"BOOLEAN\"]", "[\"VARCHAR\"]", "[\"UBIGINT\"]", "\"UBIGINT\""]]);
        foreach (var sql in new[] { "SELECT json_structure()", "SELECT json_structure('{}',1)", "SELECT json_structure('bad')" })
        {
            await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        }
    }
}
