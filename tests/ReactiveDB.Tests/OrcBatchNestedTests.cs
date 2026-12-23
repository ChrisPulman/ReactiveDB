// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks nested values and nulls in ORC batches.</summary>
public sealed class OrcBatchNestedTests
{
    /// <summary>ORC struct type kind.</summary>
    private const int StructKind = 12;

    /// <summary>ORC list type kind.</summary>
    private const int ListKind = 10;

    /// <summary>ORC integer type kind.</summary>
    private const int IntKind = 3;

    /// <summary>Index of the nested list element column.</summary>
    private const int ListElement = 2;

    /// <summary>Index of the list element's value column.</summary>
    private const int ListValue = 3;

    /// <summary>Index of the root struct field.</summary>
    private const int InfoColumn = 4;

    /// <summary>Index of the root struct's value column.</summary>
    private const int InfoValue = 5;

    /// <summary>ORC collection length stream kind.</summary>
    private const int LengthStream = 2;

    /// <summary>Number of rows in the fixture.</summary>
    private const int RowCount = 3;

    /// <summary>Value in the first list element.</summary>
    private const int Seven = 7;

    /// <summary>Value in the first root struct.</summary>
    private const int Nine = 9;

    /// <summary>Nested struct field name.</summary>
    private const string ValueName = "value";

    /// <summary>Retains nested nulls and empty values in their corresponding batch columns.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NestedListsAndStructs()
    {
        await using var stream = OrcFixture.Create(
            RowCount,
            [(StructKind, [1, InfoColumn], ["items", "info"]), (ListKind, [ListElement], []),
                (StructKind, [ListValue], [ValueName]), (IntKind, [], []), (StructKind, [InfoValue], [ValueName]), (IntKind, [], [])],
            [(1, 0, [0xff, 0xa0]), (1, LengthStream, [0xfe, 0x02, 0x00]),
                (ListElement, 0, [0xff, 0x80]), (ListValue, 1, [0xff, 0x0e]),
                (InfoColumn, 0, [0xff, 0xa0]), (InfoValue, 0, [0xff, 0x80]), (InfoValue, 1, [0xff, 0x12])],
            [(0, 0), (0, 0), (0, 0), (0, 0), (0, 0), (0, 0)]);
        var batches = await OrcFile.ReadBatchesAsync(stream, new(), CancellationToken.None).ToArrayAsync();
        await Assert.That(batches.Length).IsEqualTo(1);
        var batch = batches[0];
        await Assert.That(batch.RowCount).IsEqualTo(RowCount);
        await Assert.That(string.Join(",", batch.FieldNames)).IsEqualTo("items,info");
        var lists = batch.GetColumn(0).ToArray();
        var structs = batch.GetColumn(1).ToArray();
        await Assert.That(lists.Length).IsEqualTo(RowCount);
        await Assert.That(structs.Length).IsEqualTo(RowCount);
        var firstList = (object?[])lists[0]!;
        await Assert.That(firstList.Length).IsEqualTo(ListElement);
        var element = (IReadOnlyDictionary<string, object?>)firstList[0]!;
        await Assert.That(element[ValueName]).IsEqualTo(Seven);
        await Assert.That(firstList[1]).IsNull();
        await Assert.That(lists[1]).IsNull();
        await Assert.That(((object?[])lists[ListElement]!).Length).IsEqualTo(0);
        var firstStruct = (IReadOnlyDictionary<string, object?>)structs[0]!;
        await Assert.That(firstStruct[ValueName]).IsEqualTo(Nine);
        await Assert.That(structs[1]).IsNull();
        var lastStruct = (IReadOnlyDictionary<string, object?>)structs[ListElement]!;
        await Assert.That(lastStruct[ValueName]).IsNull();
    }
}
