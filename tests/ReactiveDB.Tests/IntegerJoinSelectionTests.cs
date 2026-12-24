// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Tests logical selection and physical validity in integer joins.</summary>
public sealed class IntegerJoinSelectionTests
{
    /// <summary>Repeated and reordered selections retain distinct logical row offsets in a full join.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FullJoin_RepeatedSelections_PreservesLogicalRows()
    {
        const int BatchSize = 2;
        const int ThirdRow = 2;
        const int FourthRow = 3;
        const int FifthRow = 4;
        int[] leftValues = [10, 20, 10, 30];
        int[] rightValues = [10, 20, 10, 40];
        int[] leftSelection = [2, 0, 2, 1, 3];
        int[] rightSelection = [2, 0, 3, 1, 2];
        ulong[] validity = [0b0111];
        IntegerBatch[] left = [new(leftValues, validity, leftSelection)];
        IntegerBatch[] right = [new(rightValues, validity, rightSelection)];
        IntegerJoinMatch[] expected =
        [
            new(0, 0), new(0, 1), new(0, FifthRow),
            new(1, 0), new(1, 1), new(1, FifthRow),
            new(ThirdRow, 0), new(ThirdRow, 1), new(ThirdRow, FifthRow),
            new(FourthRow, FourthRow), new(FifthRow, null), new(null, ThirdRow),
        ];

        var actual = await IntegerJoinFixture.Collect(IntegerJoinKind.Full, BatchSize, left, right);

        await Assert.That(actual.Length).IsEqualTo(expected.Length);
        for (var index = 0; index < expected.Length; index++)
        {
            await Assert.That(actual[index]).IsEqualTo(expected[index]);
        }
    }

    /// <summary>Validity bits use physical indices across a word boundary even for reordered lanes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FullJoin_ValidityAcrossWordBoundary_UsesPhysicalIndices()
    {
        const int BatchSize = 2;
        const int WordBits = 64;
        const int Key = 7;
        const int TailLanes = 2;
        const int ThirdRow = 2;
        const int FourthRow = 3;
        var values = new int[WordBits + TailLanes];
        Array.Fill(values, Key);
        int[] selection = [WordBits - 1, WordBits, WordBits + 1, WordBits - TailLanes];
        ulong[] validity = [1UL << (WordBits - 1), 1UL];
        int[] rightValues = [Key, Key, Key];
        int[] rightSelection = [2, 0, 1];
        ulong[] rightValidity = [0b101];
        IntegerBatch[] left = [new(values, validity, selection)];
        IntegerBatch[] right = [new(rightValues, rightValidity, rightSelection)];
        IntegerJoinMatch[] expected =
        [
            new(0, 0), new(0, 1),
            new(1, 0), new(1, 1),
            new(ThirdRow, null), new(FourthRow, null), new(null, ThirdRow),
        ];

        var actual = await IntegerJoinFixture.Collect(IntegerJoinKind.Full, BatchSize, left, right);

        await Assert.That(actual.Length).IsEqualTo(expected.Length);
        for (var index = 0; index < expected.Length; index++)
        {
            await Assert.That(actual[index]).IsEqualTo(expected[index]);
        }
    }

    /// <summary>Selection indices changed after construction are validated when either input is read.</summary>
    /// <param name="mutateLeft">Whether the invalid index is on the left input.</param>
    /// <param name="invalidIndex">The negative or out-of-range physical index.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(true, -1)]
    [Arguments(true, 1)]
    [Arguments(false, -1)]
    [Arguments(false, 1)]
    public async Task Join_SelectionMutatedOutOfRange_Throws(bool mutateLeft, int invalidIndex)
    {
        int[] values = [1];
        int[] selection = [0];
        var selected = new IntegerBatch(values, null, selection);
        var plain = new IntegerBatch(values, null, null);
        selection[0] = invalidIndex;
        IntegerBatch[] left = [mutateLeft ? selected : plain];
        IntegerBatch[] right = [mutateLeft ? plain : selected];

        await Assert.That(async () => await IntegerJoinFixture.Collect(IntegerJoinKind.Full, 1, left, right))
            .Throws<ArgumentOutOfRangeException>();
    }
}
