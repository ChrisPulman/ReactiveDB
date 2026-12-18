// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Wildcard selection retains traversal locations.</summary>
public sealed class JsonWildcardTableTests
{
    /// <summary>First nested leaf identifier.</summary>
    private const ulong FirstLeaf = 2;

    /// <summary>Second subtree identifier.</summary>
    private const ulong SecondRoot = 3;

    /// <summary>Second nested leaf identifier.</summary>
    private const ulong SecondLeaf = 4;

    /// <summary>Checks array, object and dependent selections.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Matches()
    {
        await GroupingAssertions.CheckAsync(
            "SELECT value,fullkey,rowid FROM json_tree('[1,2]', '$[*]')",
            [["1", "$[0]", 0L], ["2", "$[1]", 1L]]);
        await GroupingAssertions.CheckAsync(
            "SELECT value,fullkey FROM json_each('{\"a\":[1],\"b\":[2]}', '$.*')",
            [["1", "$.a[0]"], ["2", "$.b[0]"]]);
        await GroupingAssertions.CheckAsync(
            "SELECT j.value,j.root FROM (VALUES ('[1,2]')) e(doc), json_tree(e.doc, '$[*]') j",
            [["1", "$[*]"], ["2", "$[*]"]]);
        await GroupingAssertions.CheckAsync(
            "SELECT id,parent,fullkey FROM json_tree('[[1],[2]]', '$[*]')",
            [[1UL, null, "$[0]"], [FirstLeaf, 1UL, "$[0][0]"], [SecondRoot, null, "$[1]"], [SecondLeaf, SecondRoot, "$[1][0]"]]);
        await GroupingAssertions.CheckAsync("SELECT * FROM json_tree('[]', '$[*]')", []);
    }
}
