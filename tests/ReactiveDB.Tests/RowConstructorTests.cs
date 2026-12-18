// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks unnamed SQL tuple construction.</summary>
public sealed class RowConstructorTests
{
    /// <summary>Preserves heterogeneous values, nesting and SQL null.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Values()
    {
        const int seven = 7;
        const int nine = 9;
        await GroupingAssertions.CheckAsync("SELECT ROW(7,'hello',NULL)[1], ROW(7,'hello',NULL)[2], ROW(7,'hello',NULL)[3], ROW(ROW('nested'))[1][1]", [[seven, "hello", null, "nested"]]);
        await GroupingAssertions.CheckAsync("SELECT alias(ROW(1)) AS tuple_name", [["tuple_name"]]);
        await GroupingAssertions.CheckAsync("SELECT struct_extract(ROW(9),1), struct_extract_at(ROW('x'),1)", [[nine, "x"]]);
    }

    /// <summary>Rejects an empty constructor.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Empty() => await Assert.That(static () => SqlStructEdit.Bind<int>("ROW", [])).Throws<FormatException>();

    /// <summary>Named field mutations reject unnamed tuple operands.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NamedRejection()
    {
        const string sql = "SELECT struct_update(ROW(1), a := 2)";
        await Assert.That(static async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }
}
