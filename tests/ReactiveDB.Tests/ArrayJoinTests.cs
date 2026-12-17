// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks list to text conversion.</summary>
public sealed class ArrayJoinTests
{
    /// <summary>Checks separators, nulls and empty lists.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Values()
    {
        const string sql = "SELECT array_to_string([1,NULL,2], '-'), array_to_string(['a','b'], ''), "
            + "array_to_string_comma_default(['a',NULL,'b']), array_to_string_comma_default([1,2]), "
            + "array_to_string([], ','), array_to_string([NULL], ','), array_to_string(NULL, ','), array_to_string([1], NULL)";
        await GroupingAssertions.CheckAsync(sql, [["1-2", "ab", "a,b", "1,2", null, null, null, null]]);
    }

    /// <summary>Rejects invalid argument counts and scalar list inputs.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Invalid()
    {
        var snapshot = new Database().Current;
        foreach (var sql in new[]
        {
            "SELECT array_to_string([1])", "SELECT array_to_string([1], ',', 'x')", "SELECT array_to_string_comma_default()",
            "SELECT array_to_string_comma_default([1], ',')", "SELECT array_to_string(1, ',')",
        })
        {
            await Assert.That(async () => await snapshot.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        }
    }
}
