// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks struct field wildcard modifiers.</summary>
public sealed class StructExpandTests
{
    /// <summary>Checks ordered exclusion, replacement and rename.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Modifiers()
    {
        const int two = 2;
        const int three = 3;
        const int ten = 10;
        await GroupingAssertions.CheckAsync(
            "SELECT s.* EXCLUDE (b) FROM (SELECT struct_pack(a := 1,b := 2,c := 3) AS s) t",
            [[1, three]]);
        await GroupingAssertions.CheckAsync(
            "SELECT s.* REPLACE (10 AS a) RENAME (b AS second) FROM (SELECT struct_pack(a := 1,b := 2) AS s) t",
            [[ten, two]]);
        await GroupingAssertions.CheckAsync(
            "SELECT s.* EXCLUDE b, t.* FROM (SELECT struct_pack(a := 1,b := 2) AS s, struct_pack(c := 3) AS t) q",
            [[1, three]]);
        await GroupingAssertions.CheckAsync(
            "SELECT s.* EXCLUDE a, 1 AS extra FROM (SELECT struct_pack(a := 1,b := 2) AS s) t",
            [[two, 1]]);
    }

    /// <summary>Rejects unknown fields in modifiers.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Invalid() =>
        await Assert.That(static async () => await new Database().Current.QuerySql(
            "SELECT s.* EXCLUDE missing FROM (SELECT struct_pack(a := 1) AS s) t",
            CancellationToken.None).SingleAsync()).Throws<ArgumentException>();
}
