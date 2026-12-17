// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>JSON inspection behavior.</summary>
public sealed class JsonInspectTests
{
    /// <summary>Object type name.</summary>
    private const string ObjectType = "OBJECT";

    /// <summary>Expected selected types.</summary>
    private static readonly object?[] ExpectedPaths = ["UBIGINT", null, null];

    /// <summary>Inspects values and nested paths.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Values()
    {
        const ulong length = 2;
        const string unsigned = "UBIGINT";
        const string sql = "SELECT json_valid('{}'), json_valid('bad'), json_type('null'), json_type('-1'), "
            + "json_type('1'), json_type('1.2'), json_type('true'), json_type('\"a\"'), json_type('{}'), "
            + "json_type('[]'), json_array_length('[1,2]'), json_array_length('{}'), "
            + "json_type('{\"a\":[1]}','/a/0'), json_type('{\"a\":[1]}','$.a[#-1]'), json_type('{}','$.missing'), json_valid(NULL)";
        await GroupingAssertions.CheckAsync(
            sql,
            [[true, false, "NULL", "BIGINT", unsigned, "DOUBLE", "BOOLEAN", "VARCHAR", ObjectType, "ARRAY", length, 0UL, unsigned, unsigned, null, null]]);
        await GroupingAssertions.CheckAsync(
            "SELECT json_type('false'), json_type('18446744073709551615'), json_type('1e99')",
            [["BOOLEAN", unsigned, "DOUBLE"]]);
    }

    /// <summary>Checks paths, nulls and invalid inputs.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Paths()
    {
        await GroupingAssertions.CheckAsync(
            "SELECT json_type('{}',NULL), json_array_length(NULL), json_type('{}',''), json_type('{}','$')",
            [[null, null, ObjectType, ObjectType]]);
        await GroupingAssertions.CheckAsync(
            "SELECT json_type('{\"a\":1}','$.\"a\"'), json_type('{}','/missing'), json_type('1','/a')",
            [["UBIGINT", null, null]]);
        var rows = await new Database().Current.QuerySql("SELECT json_type('[1]',['/0',NULL,'/9']) AS value", CancellationToken.None).ToArrayAsync();
        await Assert.That((object?[])rows[0]["value"]!).IsEquivalentTo(ExpectedPaths);
        await GroupingAssertions.CheckAsync("SELECT json_type('[1]','[no]'), json_type('[1]','[9]')", [[null, null]]);
        var snapshot = new Database().Current;
        foreach (var sql in new[] { "SELECT json_type()", "SELECT json_valid('{}',1)", "SELECT json_type('bad')", "SELECT json_type('{}','$[')", "SELECT json_type('{}','$.\"')" })
        {
            await Assert.That(async () => await snapshot.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        }
    }
}
