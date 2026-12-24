// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks decoded stripe budgets for nested field projection.</summary>
public sealed class OrcFieldBudgetTests
{
    /// <summary>ORC struct type kind.</summary>
    private const int StructKind = 12;

    /// <summary>ORC list type kind.</summary>
    private const int ListKind = 10;

    /// <summary>ORC integer type kind.</summary>
    private const int IntegerKind = 3;

    /// <summary>Nested struct column under a list.</summary>
    private const int ElementColumn = 2;

    /// <summary>First nested field in a list.</summary>
    private const int ListFirst = 3;

    /// <summary>Second nested field in a list.</summary>
    private const int ListSecond = 4;

    /// <summary>Length stream identifier.</summary>
    private const int LengthStream = 2;

    /// <summary>Decoded bytes required by the selected parent and child streams.</summary>
    private const int SelectedBytes = 6;

    /// <summary>Decoded bytes required when both children are selected.</summary>
    private const int WholeBytes = 8;

    /// <summary>First nested value.</summary>
    private const int FirstValue = 7;

    /// <summary>Second nested value.</summary>
    private const int SecondValue = 9;

    /// <summary>Top-level field name.</summary>
    private const string Device = "device";

    /// <summary>First child name.</summary>
    private const string First = "x";

    /// <summary>Second child name.</summary>
    private const string Second = "y";

    /// <summary>Charges only selected streams, including required struct and list streams.</summary>
    /// <param name="codec">ORC compression codec.</param>
    /// <param name="list">Whether the struct is inside a list.</param>
    /// <param name="batch">Whether to use the batch reader.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(1, false, false)]
    [Arguments(2, false, false)]
    [Arguments(3, false, false)]
    [Arguments(4, false, false)]
    [Arguments(5, false, false)]
    [Arguments(1, true, true)]
    [Arguments(2, true, true)]
    [Arguments(3, true, true)]
    [Arguments(4, true, true)]
    [Arguments(5, true, true)]
    [Arguments(2, false, true)]
    [Arguments(2, true, false)]
    public async Task NestedSelectionRespectsDecodedBudget(int codec, bool list, bool batch)
    {
        var selected = await ReadNestedAsync(codec, list, batch, [[Device, First]], SelectedBytes);
        await Assert.That(selected.Count).IsEqualTo(1);
        await Assert.That(selected[First]).IsEqualTo(FirstValue);
        await Assert.That(selected.ContainsKey(Second)).IsFalse();
        await Assert.That(async () => await ReadNestedAsync(codec, list, batch, [[Device, First]], SelectedBytes - 1)).Throws<FormatException>();
        await Assert.That(async () => await ReadNestedAsync(codec, list, batch, [[Device]], SelectedBytes)).Throws<FormatException>();
        var whole = await ReadNestedAsync(codec, list, batch, [[Device]], WholeBytes);
        await Assert.That(whole.Count).IsEqualTo(ElementColumn);
        await Assert.That(whole[First]).IsEqualTo(FirstValue);
        await Assert.That(whole[Second]).IsEqualTo(SecondValue);
    }

    /// <summary>Reads one selected nested value from either public reader.</summary>
    /// <param name="codec">ORC compression codec.</param>
    /// <param name="list">Whether the struct is inside a list.</param>
    /// <param name="batch">Whether to use the batch reader.</param>
    /// <param name="paths">Projected field paths.</param>
    /// <param name="budget">Decoded stripe byte limit.</param>
    /// <returns>Projected nested struct.</returns>
    private static async Task<IReadOnlyDictionary<string, object?>> ReadNestedAsync(
        int codec,
        bool list,
        bool batch,
        IReadOnlyList<IReadOnlyList<string>> paths,
        int budget)
    {
        await using var stream = Fixture(codec, list);
        var options = new OrcReadOptions { FieldPaths = paths, MaximumDecodedStripeBytes = budget };
        object? value;
        if (batch)
        {
            var result = await OrcFile.ReadBatchesAsync(stream, options, CancellationToken.None).SingleAsync();
            value = result.GetColumn(0).ToArray()[0];
        }
        else
        {
            var result = await OrcFile.ReadAsync(stream, options, CancellationToken.None).SingleAsync();
            value = result[Device];
        }

        if (list)
        {
            value = ((object?[])value!)[0];
        }

        return (IReadOnlyDictionary<string, object?>)value!;
    }

    /// <summary>Builds one nested struct with an excluded sibling stream.</summary>
    /// <param name="codec">ORC compression codec.</param>
    /// <param name="list">Whether to wrap the struct in a list.</param>
    /// <returns>Readable ORC fixture.</returns>
    private static MemoryStream Fixture(int codec, bool list) =>
        list
            ? OrcFixture.Create(
                1,
                [(StructKind, [1], [Device]), (ListKind, [ElementColumn], []), (StructKind, [ListFirst, ListSecond], [First, Second]), (IntegerKind, [], []), (IntegerKind, [], [])],
                [(1, LengthStream, [0xff, 0x01]), (ElementColumn, 0, [0xff, 0x80]), (ListSecond, 1, [0xff, 0x12]), (ListFirst, 1, [0xff, 0x0e])],
                [(0, 0), (0, 0), (0, 0), (0, 0), (0, 0)],
                codec: codec)
            : OrcFixture.Create(
                1,
                [(StructKind, [1], [Device]), (StructKind, [ElementColumn, IntegerKind], [First, Second]), (IntegerKind, [], []), (IntegerKind, [], [])],
                [(1, 0, [0xff, 0x80]), (ElementColumn, 0, [0xff, 0x80]), (IntegerKind, 1, [0xff, 0x12]), (ElementColumn, 1, [0xff, 0x0e])],
                [(0, 0), (0, 0), (0, 0), (0, 0)],
                codec: codec);
}
