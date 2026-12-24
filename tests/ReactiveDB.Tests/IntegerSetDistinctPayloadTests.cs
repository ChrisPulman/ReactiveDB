// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks that distinct keys retain the first complete row.</summary>
public sealed class IntegerSetDistinctPayloadTests
{
    /// <summary>First column index.</summary>
    private const int FirstColumn = 0;

    /// <summary>Third column index.</summary>
    private const int ThirdColumn = 2;

    /// <summary>Fourth column index.</summary>
    private const int FourthColumn = 3;

    /// <summary>Number of columns.</summary>
    private const int FourColumns = 4;

    /// <summary>First physical index.</summary>
    private const int First = 0;

    /// <summary>Second physical index.</summary>
    private const int Second = 1;

    /// <summary>Third physical index.</summary>
    private const int Third = 2;

    /// <summary>Fourth physical index.</summary>
    private const int Fourth = 3;

    /// <summary>Fifth physical index.</summary>
    private const int Fifth = 4;

    /// <summary>Sixth physical index.</summary>
    private const int Sixth = 5;

    /// <summary>First key value.</summary>
    private const int One = 1;

    /// <summary>Second key value.</summary>
    private const int Two = 2;

    /// <summary>Third key value.</summary>
    private const int Ten = 10;

    /// <summary>Fourth key value.</summary>
    private const int Eleven = 11;

    /// <summary>Fifth key value.</summary>
    private const int Twenty = 20;

    /// <summary>Sixth key value.</summary>
    private const int Thirty = 30;

    /// <summary>Seventh key value.</summary>
    private const int ThirtyOne = 31;

    /// <summary>First retained payload.</summary>
    private const int FirstPayload = 100;

    /// <summary>First duplicate payload.</summary>
    private const int DuplicatePayload = 101;

    /// <summary>Second retained payload.</summary>
    private const int SecondPayload = 200;

    /// <summary>Second duplicate payload.</summary>
    private const int SecondDuplicatePayload = 201;

    /// <summary>Third retained payload.</summary>
    private const int ThirdPayload = 300;

    /// <summary>Later duplicate payload.</summary>
    private const int LaterFirstPayload = 400;

    /// <summary>Later payload for a key whose first payload is null.</summary>
    private const int LaterNullPayload = 500;

    /// <summary>Last retained payload.</summary>
    private const int LastPayload = 600;

    /// <summary>Value hidden by a null mask.</summary>
    private const int InvalidValue = 999;

    /// <summary>Physical mask for first and third values.</summary>
    private static readonly ulong[] FirstAndThirdValid = [0b101];

    /// <summary>Physical mask for first five values.</summary>
    private static readonly ulong[] FirstFiveValid = [0b011111];

    /// <summary>First physical column.</summary>
    private static readonly int[] FirstValues = [One, InvalidValue, One];

    /// <summary>Payload physical column.</summary>
    private static readonly int[] PayloadValues = [DuplicatePayload, FirstPayload, SecondDuplicatePayload, SecondPayload, ThirdPayload, InvalidValue];

    /// <summary>Third physical column.</summary>
    private static readonly int[] ThirdValues = [Twenty, Ten, Eleven];

    /// <summary>Fourth physical column.</summary>
    private static readonly int[] FourthValues = [Thirty, InvalidValue, ThirtyOne];

    /// <summary>First column's logical selection.</summary>
    private static readonly int[] FirstSelection = [Third, First, Second, Second, First, Second];

    /// <summary>Payload column's logical selection.</summary>
    private static readonly int[] PayloadSelection = [Second, First, Fourth, Third, Fifth, Sixth];

    /// <summary>Third column's logical selection.</summary>
    private static readonly int[] ThirdSelection = [Second, Second, First, First, Third, First];

    /// <summary>Fourth column's logical selection.</summary>
    private static readonly int[] FourthSelection = [Second, Second, First, First, Second, Third];

    /// <summary>Uses reordered key columns and independently selected values and masks.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task NoncontiguousKeysRetainEarliestPayloadAcrossBatches()
    {
        // The selections align logical rows even though the physical orders differ.
        IntegerSetBatch[] input =
        [
            new(
                new IntegerBatch(FirstValues, FirstAndThirdValid, FirstSelection),
                new IntegerBatch(PayloadValues, FirstFiveValid, PayloadSelection),
                new IntegerBatch(ThirdValues, null, ThirdSelection),
                new IntegerBatch(FourthValues, FirstAndThirdValid, FourthSelection)),
            new(
                IntegerSetData.Batch(One, null, null, Two),
                IntegerSetData.Batch(LaterFirstPayload, null, LaterNullPayload, LastPayload),
                IntegerSetData.Batch(Ten, Twenty, Twenty, null),
                IntegerSetData.Batch(null, Thirty, ThirtyOne, Thirty)),
        ];
        int[] keyColumns = [FourthColumn, FirstColumn, ThirdColumn];
        int?[][] expected =
        [
            [One, null, One, null, Two],
            [FirstPayload, SecondPayload, ThirdPayload, null, LastPayload],
            [Ten, Twenty, Eleven, Twenty, null],
            [null, Thirty, null, ThirtyOne, Thirty],
        ];

        var output = new List<IntegerSetBatch>();
        await foreach (var batch in input.ToAsyncEnumerable().DistinctByBatchesAsync(keyColumns, CancellationToken.None))
        {
            await Assert.That(batch.ColumnCount).IsEqualTo(FourColumns);
            output.Add(batch);
        }

        for (var column = FirstColumn; column < FourColumns; column++)
        {
            var values = new List<IntegerBatch>();
            foreach (var batch in output)
            {
                values.Add(batch[column]);
            }

            var actual = await IntegerSetData.Read(values.ToAsyncEnumerable());
            await Assert.That(actual.AsSpan().SequenceEqual(expected[column])).IsTrue();
        }
    }
}
