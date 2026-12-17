// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Union scalar contracts.</summary>
public sealed class UnionValueTests
{
    /// <summary>Preserves tags and null members.</summary>
    /// <returns>Completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task Values() => GroupingAssertions.CheckAsync(
        "SELECT union_tag(union_value(k := NULL)), union_extract(union_value(k := 1), 'K'), union_extract(union_value(k := NULL), 'k'), union_tag(NULL), union_extract(NULL, 'k')",
        [["k", 1, null, null, null]]);

    /// <summary>Rejects invalid union operands.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Invalid()
    {
        foreach (var sql in new[]
        {
            "SELECT union_value(a := 1,b := 2)",
            "SELECT union_tag()",
            "SELECT union_extract(1)",
            "SELECT union_tag(1)",
            "SELECT union_extract(union_value(a := 1),'b')",
            "SELECT union_extract(union_value(a := 1),NULL)",
            "SELECT union_extract(union_value(a := 1),1)",
        })
        {
            await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        }
    }
}
