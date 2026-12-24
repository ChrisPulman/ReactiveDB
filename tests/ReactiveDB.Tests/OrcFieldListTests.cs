// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks nested struct projection through nullable ORC lists.</summary>
public sealed class OrcFieldListTests
{
    /// <summary>ORC struct type kind.</summary>
    private const int StructKind = 12;

    /// <summary>ORC list type kind.</summary>
    private const int ListKind = 10;

    /// <summary>ORC integer type kind and first element field column.</summary>
    private const int IntegerKind = 3;

    /// <summary>List element struct column and expected element count.</summary>
    private const int ElementColumn = 2;

    /// <summary>Second element field column.</summary>
    private const int SecondColumn = 4;

    /// <summary>Collection length stream kind.</summary>
    private const int LengthStream = 2;

    /// <summary>Number of rows in the fixture.</summary>
    private const int RowCount = 3;

    /// <summary>First element field value.</summary>
    private const int FirstValue = 7;

    /// <summary>Second element field value.</summary>
    private const int SecondValue = 9;

    /// <summary>List field name.</summary>
    private const string Items = "items";

    /// <summary>First nested field.</summary>
    private const string First = "x";

    /// <summary>Second nested field.</summary>
    private const string Second = "y";

    /// <summary>Preserves null lists, null elements and empty lists while selecting nested fields.</summary>
    /// <param name="batches">Whether to read column batches instead of rows.</param>
    /// <param name="twoFields">Whether to select both nested fields in reverse order.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(false, true)]
    [Arguments(true, false)]
    [Arguments(true, true)]
    public async Task ProjectsStructFieldsWithinLists(bool batches, bool twoFields)
    {
        await using var stream = Fixture();
        IReadOnlyList<IReadOnlyList<string>> paths = twoFields
            ? [[Items, Second], [Items, First]]
            : [[Items, Second]];
        var options = new OrcReadOptions { FieldPaths = paths };
        object?[] values;
        if (batches)
        {
            var result = await OrcFile.ReadBatchesAsync(stream, options, CancellationToken.None).ToArrayAsync();
            await Assert.That(result.Length).IsEqualTo(1);
            await Assert.That(result[0].RowCount).IsEqualTo(RowCount);
            await Assert.That(string.Join(",", result[0].FieldNames)).IsEqualTo(Items);
            values = result[0].GetColumn(0).ToArray();
        }
        else
        {
            var result = await OrcFile.ReadAsync(stream, options, CancellationToken.None).ToArrayAsync();
            await Assert.That(result.Length).IsEqualTo(RowCount);
            values = Array.ConvertAll(result, static row => row[Items]);
        }

        await CheckValuesAsync(values, twoFields);
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Checks list and struct values after projection.</summary>
    /// <param name="values">Projected list column.</param>
    /// <param name="twoFields">Whether both fields were requested.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task CheckValuesAsync(object?[] values, bool twoFields)
    {
        await Assert.That(values.Length).IsEqualTo(RowCount);
        var firstList = (object?[])values[0]!;
        await Assert.That(firstList.Length).IsEqualTo(ElementColumn);
        var first = (IReadOnlyDictionary<string, object?>)firstList[0]!;
        await Assert.That(first[Second]).IsEqualTo(SecondValue);
        await Assert.That(first.ContainsKey(First)).IsEqualTo(twoFields);
        await Assert.That(string.Join(",", first.Keys)).IsEqualTo(twoFields ? "y,x" : Second);
        if (twoFields)
        {
            await Assert.That(first[First]).IsEqualTo(FirstValue);
        }

        await Assert.That(firstList[1]).IsNull();
        await Assert.That(values[1]).IsNull();
        await Assert.That(((object?[])values[ElementColumn]!).Length).IsEqualTo(0);
    }

    /// <summary>Builds a list of two-field structs with null and empty entries.</summary>
    /// <returns>ORC fixture positioned at the start.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static MemoryStream Fixture() => OrcFixture.Create(
        RowCount,
        [(StructKind, [1], [Items]), (ListKind, [ElementColumn], []),
            (StructKind, [IntegerKind, SecondColumn], [First, Second]), (IntegerKind, [], []), (IntegerKind, [], [])],
        [(1, 0, [0xff, 0xa0]), (1, LengthStream, [0xfe, 0x02, 0x00]),
            (ElementColumn, 0, [0xff, 0x80]), (IntegerKind, 1, [0xff, 0x0e]), (SecondColumn, 1, [0xff, 0x12])],
        [(0, 0), (0, 0), (0, 0), (0, 0), (0, 0)]);
}
