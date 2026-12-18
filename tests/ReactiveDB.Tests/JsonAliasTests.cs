// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Column labels on JSON traversal sources.</summary>
public sealed class JsonAliasTests
{
    /// <summary>Unsigned numeric declaration.</summary>
    private const string UnsignedType = "UBIGINT";

    /// <summary>Checks partial labels, typed access and hidden fields.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Labels()
    {
        await GroupingAssertions.CheckAsync(
            "SELECT j.k,j.v,j.type,j.root,j.rowid,typeof(j.v) FROM json_each('[1]') j(k,v) WHERE j.k = '0'",
            [["0", "1", UnsignedType, "$", 0L, "JSON"]]);
        await GroupingAssertions.CheckAsync(
            "SELECT j.k,j.v,j.root,j.rowid FROM (VALUES ('[1]')) e(doc), json_each(e.doc) j(k,v)",
            [["0", "1", "$", 0L]]);
        await GroupingAssertions.CheckAsync(
            "SELECT j.* FROM json_tree('1') j(k,v)",
            [[null, "1", UnsignedType, "1", 0UL, null, "$", "$"]]);
        await GroupingAssertions.CheckAsync(
            "SELECT DISTINCT * FROM json_each('1') j(k,v)",
            [[null, "1", UnsignedType, "1", 0UL, null, "$", "$"]]);
        await GroupingAssertions.CheckAsync(
            "SELECT * FROM json_each('1') j(k,v)",
            [[null, "1", UnsignedType, "1", 0UL, null, "$", "$"]]);
        await GroupingAssertions.CheckAsync(
            "SELECT * FROM json_tree('1') AS j(k,v,t,a,i,p,f,x)",
            [[null, "1", UnsignedType, "1", 0UL, null, "$", "$"]]);
        await GroupingAssertions.CheckAsync(
            "SELECT j.k,j.v,j.root FROM (VALUES ('[1]'),(NULL)) e(doc) LEFT JOIN LATERAL json_each(e.doc) j(k,v) ON true WHERE j.k = '0' OR j.k IS NULL",
            [["0", "1", "$"], [null, null, null]]);
    }

    /// <summary>Rejects invalid alias counts and collisions.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InvalidLabels()
    {
        foreach (var sql in new[]
        {
            "SELECT * FROM json_each('1') j(a,b,c,d,e,f,g,h,i)",
            "SELECT * FROM json_each('1') j(a,a)",
            "SELECT * FROM json_each('1') j(value)",
            "SELECT * FROM json_each('1') j(json)",
            "SELECT * FROM json_each('1') j(root)",
            "SELECT * FROM json_each('1') j(rowid)",
        })
        {
            await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        }
    }
}
