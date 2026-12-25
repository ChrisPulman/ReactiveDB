// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Admin;

namespace ReactiveDB.UI.Tests.Data.Admin;

/// <summary>Checks which indexes count as superfluous.</summary>
public sealed class IndexAdviceTests
{
    /// <summary>First column.</summary>
    private const string First = "a";

    /// <summary>Second column.</summary>
    private const string Second = "b";

    /// <summary>Indexed table.</summary>
    private const string Table = "t";

    /// <summary>Size of the larger index.</summary>
    private const long LargeSize = 9;

    /// <summary>A shorter index and an equal one are superfluous. A key, a unique index and another order are not.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task OnlyCoveredIndexesAreNamed()
    {
        var advice = IndexAdvice.Find(
        [
            Index(string.Empty, [First], true, true),
            Index("long", [First, Second]),
            Index("same", [First, Second]),
            Index("short", [First]),
            Index("unique", [First], true),
            Index("reverse", [Second, First]),
            Index("partial", [First]) with { Method = "WHERE b > 0" },
            new("other", Table, "elsewhere", [First], false, false),
        ]);
        await Assert.That(Names(advice)).IsEqualTo("same<long, short<the key, unique<the key");
    }

    /// <summary>An index that needs a value for every column is only replaced by one with the same columns, whatever their order.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LookupsNeedAllColumns()
    {
        var advice = IndexAdvice.Find(
        [
            Index("ab", [First, Second]) with { IsLookup = true }, Index("ba", [Second, First]) with { IsLookup = true }, Index("a", [First]) with { IsLookup = true },
        ]);
        await Assert.That(Names(advice)).IsEqualTo("ba<ab");
    }

    /// <summary>Columns that the source does not know are left out, and an empty list keeps all of them.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UnknownColumnsAreLeftOut()
    {
        var file = IndexAdvice.Find([new(string.Empty, Table, "ab", [First, Second], false, false), new(string.Empty, Table, "a", [First], false, false)]);
        await Assert.That(file.Columns[0].Title).IsEqualTo(AdminNames.Table);
        await Assert.That(file.Columns[^1].Title).IsEqualTo(AdminNames.Reason);
        await Assert.That(file.Rows[0].Length).IsEqualTo(file.Columns.Count);
        await Assert.That(IndexAdvice.Find([]).Columns[0].Title).IsEqualTo(AdminNames.Schema);
    }

    /// <summary>The largest superfluous index comes first.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LargestComesFirst()
    {
        var advice = IndexAdvice.Find(
        [
            Index("ab", [First, Second]), Index("small", [First]) with { Bytes = 1 }, Index("large", [First]) with { Bytes = LargeSize },
        ]);
        await Assert.That(advice.Row(0).Text(AdminNames.Index)).IsEqualTo("large");
    }

    /// <summary>Creates an index of the same table.</summary>
    /// <param name="name">Name.</param>
    /// <param name="parts">Columns.</param>
    /// <param name="isUnique">Whether it is unique.</param>
    /// <param name="isKey">Whether it belongs to a key.</param>
    /// <returns>The index.</returns>
    private static AdminIndex Index(string name, string[] parts, bool isUnique = false, bool isKey = false) => new("main", Table, name, parts, isUnique, isKey);

    /// <summary>Writes the superfluous indexes and those that cover them.</summary>
    /// <param name="table">Advice.</param>
    /// <returns>Short text.</returns>
    private static string Names(AdminTable table)
    {
        var names = new List<string>();
        for (var index = 0; index < table.Rows.Length; index++)
        {
            names.Add($"{table.Row(index).Text(AdminNames.Index)}<{table.Row(index).Text(IndexAdvice.KeptBy)}");
        }

        return string.Join(", ", names);
    }
}
