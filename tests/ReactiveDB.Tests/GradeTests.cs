// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies sorted list positions.</summary>
public sealed class GradeTests
{
    /// <summary>Checks aliases, options, empty and null lists.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Positions()
    {
        const long two = 2;
        foreach (var name in new[] { "list_grade_up", "array_grade_up", "grade_up" })
        {
            await GroupingAssertions.CheckAsync($"SELECT {name}([3,1,2])[1], {name}([3,1,2],'DESC')[1], {name}([NULL,1],'ASC','NULLS FIRST')[1]", [[two, 1L, 1L]]);
            await GroupingAssertions.CheckAsync($"SELECT length({name}([])), {name}(NULL), {name}([1],NULL), {name}([1],'ASC',NULL)", [[0L, null, null, null]]);
        }
    }

    /// <summary>Preserves duplicate ordering on typed arrays.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Typed()
    {
        const int size = 32;
        var items = new int[size];
        var columns = new Dictionary<string, Func<int[], object?>> { ["v"] = static row => row };
        var row = await new[] { items }.ToAsyncEnumerable().QuerySql("SELECT list_grade_up(v) AS g FROM inputs", columns).SingleAsync();
        var positions = (System.Collections.IList)row["g"]!;
        for (var i = 0; i < size; i++)
        {
            await Assert.That(positions[i]).IsEqualTo((long)i + 1);
        }
    }

    /// <summary>Rejects invalid options and arity.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Invalid()
    {
        foreach (var args in new[] { string.Empty, "[1],'bad'", "[1],'ASC','bad'", "[1],'ASC','NULLS LAST',1" })
        {
            await Assert.That(async () => await new Database().Current.QuerySql($"SELECT list_grade_up({args})", CancellationToken.None).SingleAsync()).Throws<FormatException>();
        }
    }
}
