// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Tests.Data.Editing;

namespace ReactiveDB.UI.Tests.Data.Schema;

/// <summary>Checks queries that return only some columns.</summary>
public sealed class ShownColumnsTests
{
    /// <summary>A query returns the named columns in their order, and still filters and orders by the others.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task ColumnsAreSelected()
    {
        var table = TestTable.Create("items", "id INTEGER!;order VARCHAR;amount INTEGER", "id", "main");
        var query = new TableQuery(table, [new(table.Columns[1], FilterOperator.Equal, ["a"])], [new("id", true)]);
        var all = SqlDialects.Native.Select(query);
        var some = SqlDialects.Native.Select(query with { Shown = [table.Columns[^1], table.Columns[1]] });
        await Assert.That(all).StartsWith("SELECT id, \"order\", amount FROM");
        await Assert.That(some).StartsWith("SELECT amount, \"order\" FROM");
        await Assert.That(some[some.IndexOf("FROM", StringComparison.Ordinal)..]).IsEqualTo(all[all.IndexOf("FROM", StringComparison.Ordinal)..]);
    }
}
