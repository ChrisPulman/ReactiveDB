// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Editing;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.State.Tables;
using ReactiveDB.UI.Tests.Data.Editing;

namespace ReactiveDB.UI.Tests.State.Tables;

/// <summary>Checks that an arrangement survives a change of the table.</summary>
public sealed class TableArrangementTests
{
    /// <summary>Name of the table.</summary>
    private const string Table = "items";

    /// <summary>Stored amount.</summary>
    private const int Amount = 3;

    /// <summary>Column names of the arrangement.</summary>
    private static readonly string[] Order = ["c", "gone", "a", "b"];

    /// <summary>Unknown columns are left out, new ones follow, and conditions and sort keys only use columns that exist.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task ArrangementFollowsTheTable()
    {
        var table = TestTable.Create(Table, "a INTEGER!;b VARCHAR;c INTEGER;d INTEGER", "a");
        static FilterCondition Missing(ColumnModel column) => new(column, FilterOperator.IsEmpty, [], new(column, FilterOperator.IsEmpty, []));

        var arrangement = new TableArrangement
        {
            Order = Order,
            Hidden = new HashSet<string> { "a", "gone" },
            Filters = [Missing(new("gone", "INTEGER")), Missing(table.Columns[1])],
            Sort = [new("gone", false), new("c", true)],
            Find = "x",
        };
        var (order, hidden) = arrangement.Columns(table);
        await Assert.That(string.Join(' ', order)).IsEqualTo("2 0 1 3");
        await Assert.That(string.Join(' ', hidden)).IsEqualTo("0");
        var query = arrangement.ShownQuery(table);
        await Assert.That(TestRows.Generate(query.Shown!.Count, " ", index => query.Shown[index].Name)).IsEqualTo("c b d");
        await Assert.That(query.Filters.Count).IsEqualTo(1);
        await Assert.That(query.Sort.Count).IsEqualTo(1);
        await Assert.That(query.Find).IsEqualTo("x");
        await Assert.That(arrangement.IsFiltered).IsTrue();
    }

    /// <summary>Rows without a chosen order follow the key, unless the table is so large that sorting every page takes long.</summary>
    /// <param name="rows">Number of rows.</param>
    /// <param name="keys">Expected number of sort keys.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [Arguments(100L, 2)]
    [Arguments(10_000_000L, 0)]
    public async Task KeyOrdersSmallTables(long rows, int keys)
    {
        var table = TestTable.Create(Table, "a INTEGER!;b VARCHAR!;c INTEGER", "a,b") with { Rows = rows };
        await Assert.That(new TableArrangement().Query(table).Sort.Count).IsEqualTo(keys);
        await Assert.That(new TableArrangement { Sort = [new("c", true)] }.Query(table).Sort.Count).IsEqualTo(1);
    }

    /// <summary>A table whose visible columns were all removed shows the others.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task SomethingIsAlwaysVisible()
    {
        var table = TestTable.Create(Table, "a INTEGER!;b VARCHAR", "a");
        var (order, hidden) = new TableArrangement { Hidden = new HashSet<string> { "a", "b" } }.Columns(table);
        await Assert.That(order.Count).IsEqualTo(1 + 1);
        await Assert.That(hidden).IsEmpty();
    }

    /// <summary>The versions of a disputed row are compared as texts.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task ConflictsShowEveryVersion()
    {
        var table = TestTable.Create(Table, "a INTEGER!;b VARCHAR;c INTEGER", "a");
        var change = new RowChange(RowChangeKind.Update, [1, "old", Amount], new Dictionary<string, object?> { ["b"] = "mine" });
        var item = ConflictItem.Create(table, change, [1, "theirs", Amount + 1]);
        await Assert.That(item.Explanation).IsEqualTo("Somebody changed this row meanwhile.");
        await Assert.That(TestRows.Generate(item.Fields.Count, "; ", index => Text(item.Fields[index]))).IsEqualTo("a 1 1 1; b old mine theirs !; c 3 (not changed) 4");
        await Assert.That(ConflictItem.Create(table, change, null).Explanation).IsEqualTo("Somebody deleted this row meanwhile.");
    }

    /// <summary>Joins the versions of a value.</summary>
    /// <param name="field">Value.</param>
    /// <returns>The text.</returns>
    private static string Text(ConflictField field) => $"{field.Name} {field.Original} {field.Mine} {field.Current}{(field.IsDisputed ? " !" : string.Empty)}";
}
