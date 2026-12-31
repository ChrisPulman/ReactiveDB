// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Constant JSON relation traversal and ordinary query operations.</summary>
public sealed class JsonTableTests
{
    /// <summary>Identifier of the first object member containing an array.</summary>
    private const ulong ArrayId = 2;

    /// <summary>Identifier of the first nested array item.</summary>
    private const ulong FirstChildId = 3;

    /// <summary>Identifier of the second nested array item.</summary>
    private const ulong SecondChildId = 4;

    /// <summary>Identifier of a scalar following a one item array.</summary>
    private const ulong SelectedScalarId = 5;

    /// <summary>Identifier of a scalar following a two item array.</summary>
    private const ulong SiblingId = 6;

    /// <summary>Two qualifying values or a zero based row index of two.</summary>
    private const long PairCount = 2;

    /// <summary>Zero based index of the fourth emitted row.</summary>
    private const long FourthRowId = 3;

    /// <summary>Zero based index of the fifth emitted row.</summary>
    private const long FifthRowId = 4;

    /// <summary>Unsigned identifier and number type.</summary>
    private const string UnsignedType = "UBIGINT";

    /// <summary>JSON string type.</summary>
    private const string StringType = "VARCHAR";

    /// <summary>JSON boolean type.</summary>
    private const string BooleanType = "BOOLEAN";

    /// <summary>Serialized false atom.</summary>
    private const string FalseJson = "false";

    /// <summary>Checks depth first identifiers, scalar JSON atoms and parent paths.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Tree()
    {
        await GroupingAssertions.CheckAsync(
            """SELECT key,value,type,atom,id,parent,fullkey,path,rowid FROM json_tree('{"a":[1,true],"b":null}')""",
            [
                [null, "{\"a\":[1,true],\"b\":null}", "OBJECT", null, 0UL, null, "$", "$", 0L],
                ["a", "[1,true]", "ARRAY", null, ArrayId, 0UL, "$.a", "$", 1L],
                ["0", "1", UnsignedType, "1", FirstChildId, ArrayId, "$.a[0]", "$.a", PairCount],
                ["1", "true", BooleanType, "true", SecondChildId, ArrayId, "$.a[1]", "$.a", FourthRowId],
                ["b", "null", "NULL", null, SiblingId, 0UL, "$.b", "$", FifthRowId],
            ]);
        await GroupingAssertions.CheckAsync("""SELECT key,id,parent FROM json_each('{"a":[1,true],"b":null}')""", [["a", ArrayId, null], ["b", SiblingId, null]]);
        await GroupingAssertions.CheckAsync(
            """SELECT key,id,parent,fullkey,path FROM json_tree('{"a":[1,true],"b":null}','$.a')""",
            [
                [null, ArrayId, null, "$.a", "$.a"],
                ["0", FirstChildId, ArrayId, "$.a[0]", "$.a"],
                ["1", SecondChildId, ArrayId, "$.a[1]", "$.a"],
            ]);
    }

    /// <summary>Checks path selection, filtering, grouping, aliases and virtual fields.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Queries()
    {
        await GroupingAssertions.CheckAsync("""SELECT j.key,j.value,j.id,j.parent FROM json_each('{"a":[1,2],"b":3}','/a') AS j ORDER BY j.id DESC LIMIT 1""", [["1", "2", SecondChildId, null]]);
        await GroupingAssertions.CheckAsync(
            "SELECT type,count(*) AS n FROM json_tree('[1,2,false]') WHERE parent IS NOT NULL GROUP BY type ORDER BY type",
            [[BooleanType, 1L], [UnsignedType, PairCount]]);
        await GroupingAssertions.CheckAsync("SELECT json,root,rowid,typeof(id),typeof(value),typeof(key) FROM json_each('1')", [["1", "$", 0L, UnsignedType, "JSON", StringType]]);
        await GroupingAssertions.CheckAsync("SELECT value FROM json_each('\"it''s FROM json_tree(x)\"')", [["\"it\u0027s FROM json_tree(x)\""]]);
        await GroupingAssertions.CheckAsync("SELECT count(*) FROM json_each('[1]') UNION ALL SELECT count(*) FROM json_tree('[1]')", [[1L], [PairCount]]);
        await GroupingAssertions.CheckAsync("SELECT j.*,j.rowid FROM json_each('1') AS j", [[null, "1", UnsignedType, "1", 0UL, null, "$", "$", 0L]]);
        await GroupingAssertions.CheckAsync("SELECT j.* EXCLUDE(value,type,atom,id,parent,fullkey,path) FROM json_each('1') AS j", [[null]]);
        await GroupingAssertions.CheckAsync("SELECT * FROM json_each('false')", [[null, FalseJson, BooleanType, FalseJson, 0UL, null, "$", "$"]]);
        await GroupingAssertions.CheckAsync("""SELECT key,id,parent,fullkey FROM json_each('{"a":[1],"b":2,"c":3}','$.b')""", [[null, SelectedScalarId, null, "$.b"]]);
        await GroupingAssertions.CheckAsync("SELECT key FROM json_tree('[1,2]') LIMIT 1", [[null]]);
    }

    /// <summary>Checks all kinds, empty relations, null arguments and escaped members.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Boundaries()
    {
        foreach (var json in new[] { "{}", "[]" })
        {
            await GroupingAssertions.CheckAsync($"SELECT * FROM json_each('{json}')", []);
        }

        await GroupingAssertions.CheckAsync(
            "SELECT type,value,atom FROM json_each('[-1,1.5,false,\"x\",18446744073709551615]')",
            [
                ["BIGINT", "-1", "-1"], ["DOUBLE", "1.5", "1.5"], [BooleanType, FalseJson, FalseJson],
                [StringType, "\"x\"", "\"x\""], [UnsignedType, "18446744073709551615", "18446744073709551615"],
            ]);
        await GroupingAssertions.CheckAsync("SELECT key,value,parent FROM json_each('null')", [[null, "null", null]]);
        await GroupingAssertions.CheckAsync("""SELECT fullkey FROM json_each('{"a.b":1,"":2,"a_b":3}')""", [["$.\"a.b\""], ["$.\"\""], ["$.a_b"]]);
        foreach (var sql in new[] { "SELECT * FROM json_each(NULL)", "SELECT * FROM json_each('1',NULL)", "SELECT * FROM json_each('{}','$.missing')" })
        {
            await GroupingAssertions.CheckAsync(sql, []);
        }

        foreach (var sql in new[]
        {
            "SELECT * FROM json_each('bad')", "SELECT * FROM json_tree('{}','$[')", "SELECT * FROM json_each()", "SELECT * FROM json_tree('1','x','y')", "SELECT * FROM json_each(column)",
            "SELECT * FROM json_each('1') j(k,v,t,a,i,p,f,x,extra)", "SELECT * FROM json_each('1') CROSS JOIN input",
        })
        {
            await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        }
    }

    /// <summary>Checks both query and consumer cancellation, including after an emitted value.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Cancellation()
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        await Assert.That(async () => await new Database().Current.QuerySql("SELECT * FROM json_tree('[1]')", cancelled.Token).ToArrayAsync()).Throws<OperationCanceledException>();
        using var consumer = new CancellationTokenSource();
        using var queryCancellation = new CancellationTokenSource();
        var query = new Database().Current.QuerySql("SELECT * FROM json_tree('[1,2]')", queryCancellation.Token);
        const int expectedCount = 3;
        var complete = await query.ToArrayAsync(consumer.Token);
        await Assert.That(complete.Length).IsEqualTo(expectedCount);
        await using var reader = query.GetAsyncEnumerator(consumer.Token);
        await Assert.That(await reader.MoveNextAsync()).IsTrue();
        await consumer.CancelAsync();
        await Assert.That(async () => await reader.MoveNextAsync()).Throws<OperationCanceledException>();
    }

    /// <summary>Checks ordered member categories and the root, array and child nodes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MemberTypes()
    {
        const long nodes = 3;
        await GroupingAssertions.CheckAsync(
            """SELECT key,type FROM json_each('{"a":1,"b":true}')""",
            [["a", "UBIGINT"], ["b", "BOOLEAN"]]);
        await GroupingAssertions.CheckAsync("""SELECT count(*) FROM json_tree('{"a":[1]}')""", [[nodes]]);
    }
}
