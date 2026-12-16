// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks conditional struct field metadata.</summary>
public sealed class ComputedStructTests
{
    /// <summary>Checks lazy conditionals, null branches and field-name unions.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Conditional()
    {
        const int two = 2;
        await GroupingAssertions.CheckAsync(
            "SELECT s.* FROM (SELECT IF(true,struct_pack(a := 1),struct_pack(b := 2)) AS s) t",
            [[1, null]]);
        await GroupingAssertions.CheckAsync(
            "SELECT s.* FROM (SELECT CASE WHEN false THEN struct_pack(a := 1) ELSE struct_pack(b := 2) END AS s) t",
            [[null, two]]);
        await GroupingAssertions.CheckAsync(
            "SELECT unnest(struct_pack(child := IF(true,struct_pack(a := 1),NULL)), recursive := true)",
            [[1]]);
        await GroupingAssertions.CheckAsync(
            "SELECT unnest(struct_pack(child := IF(false,struct_pack(a := 1),NULL)), recursive := true)",
            [[null]]);
        await GroupingAssertions.CheckAsync(
            "SELECT s.* FROM (SELECT COALESCE(NULL,struct_pack(a := 1,b := 2)) AS s) t",
            [[1, two]]);
        await GroupingAssertions.CheckAsync(
            "SELECT s.* FROM (SELECT IF(false,struct_pack(a := 1),NULL) AS s) t",
            [[null]]);
        await GroupingAssertions.CheckAsync(
            "SELECT unnest(s, recursive := true) FROM (SELECT IF(true,struct_pack(child := struct_pack(a := 1)),NULL) AS s) t",
            [[1]]);
    }

    /// <summary>Checks branches preserve null and scalar execution behavior.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task NullAndInvalid()
    {
        await GroupingAssertions.CheckAsync(
            "SELECT s.* FROM (SELECT CASE WHEN false THEN struct_pack(a := 1) END AS s) t",
            [[null]]);
        await Assert.That(static async () => await new Database().Current.QuerySql(
            "SELECT s.* FROM (SELECT IF(false,struct_pack(a := 1),1) AS s) t",
            CancellationToken.None).SingleAsync()).Throws<FormatException>();
    }
}
