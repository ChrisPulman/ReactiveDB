// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB;

namespace Smoke;

/// <summary>Exercises composite integer batch sets in the packaged Native AOT consumer.</summary>
internal static class CompositeBatchSetChecks
{
    /// <summary>Second device and sensor identifier.</summary>
    private const int SecondKey = 2;

    /// <summary>Payload retained for the first key.</summary>
    private const int FirstPayload = 10;

    /// <summary>Payload retained for the second key.</summary>
    private const int SecondPayload = 20;

    /// <summary>Discarded payload for a repeated key.</summary>
    private const int DuplicatePayload = 99;

    /// <summary>First batch device values.</summary>
    private static readonly int[] FirstDevices = [1, 1, 1];

    /// <summary>First batch sensor values.</summary>
    private static readonly int[] FirstSensors = [0, SecondKey, 0];

    /// <summary>First batch payload values.</summary>
    private static readonly int[] FirstPayloads = [FirstPayload, SecondPayload, FirstPayload];

    /// <summary>Device values in the second batch and right operand.</summary>
    private static readonly int[] OtherDevices = [1, SecondKey];

    /// <summary>Sensor values in the second batch and right operand.</summary>
    private static readonly int[] OtherSensors = [0, SecondKey];

    /// <summary>Second batch payload values.</summary>
    private static readonly int[] OtherPayloads = [DuplicatePayload, 0];

    /// <summary>Right operand payload values.</summary>
    private static readonly int[] RightPayloads = [FirstPayload, 0];

    /// <summary>Validity mask selecting the middle of three lanes.</summary>
    private static readonly ulong[] MiddleValid = [0b010];

    /// <summary>Validity mask selecting the second of two lanes.</summary>
    private static readonly ulong[] SecondValid = [0b10];

    /// <summary>Validity mask selecting the first of two lanes.</summary>
    private static readonly ulong[] FirstValid = [0b01];

    /// <summary>Composite key column positions.</summary>
    private static readonly int[] Keys = [0, 1];

    /// <summary>Input batches used for both operations.</summary>
    private static readonly IntegerSetBatch[] Left =
    [
        new(
            new IntegerBatch(FirstDevices, null, null),
            new IntegerBatch(FirstSensors, MiddleValid, null),
            new IntegerBatch(FirstPayloads, null, null)),
        new(
            new IntegerBatch(OtherDevices, null, null),
            new IntegerBatch(OtherSensors, SecondValid, null),
            new IntegerBatch(OtherPayloads, FirstValid, null)),
    ];

    /// <summary>Right operand for full-row intersection.</summary>
    private static readonly IntegerSetBatch[] Right =
    [
        new(
            new IntegerBatch(OtherDevices, null, null),
            new IntegerBatch(OtherSensors, SecondValid, null),
            new IntegerBatch(RightPayloads, FirstValid, null)),
    ];

    /// <summary>Expected first occurrences for the composite keys.</summary>
    private static readonly long?[][] DistinctRows = [[1, null, FirstPayload], [1, SecondKey, SecondPayload], [SecondKey, SecondKey, null]];

    /// <summary>Expected matching full rows in left encounter order.</summary>
    private static readonly long?[][] IntersectionRows = [[1, null, FirstPayload], [SecondKey, SecondKey, null]];

    /// <summary>Checks composite null keys, payload retention and full-row intersection counts.</summary>
    /// <returns>Completion of composite set verification.</returns>
    /// <exception cref="InvalidOperationException">A result row differs from the expected row.</exception>
    internal static async Task VerifyAsync()
    {
        var token = CancellationToken.None;
        var distinct = await Left.ToAsyncEnumerable().DistinctByBatchesAsync(Keys, token)
            .ToArrayAsync(token).ConfigureAwait(false);
        RequireRows(distinct, DistinctRows);

        var intersection = await Left.ToAsyncEnumerable().SetBatchesAsync(
            Right.ToAsyncEnumerable(),
            IntegerSetOperation.IntersectAll,
            token).ToArrayAsync(token).ConfigureAwait(false);
        RequireRows(intersection, IntersectionRows);
    }

    /// <summary>Compares all output values, nulls, columns and rows in encounter order.</summary>
    /// <param name="batches">Actual compact batches.</param>
    /// <param name="expected">Expected logical rows.</param>
    /// <exception cref="InvalidOperationException">The shape or any logical value differs.</exception>
    private static void RequireRows(IntegerSetBatch[] batches, long?[][] expected)
    {
        var position = 0;
        foreach (var batch in batches)
        {
            for (var row = 0; row < batch.Count; row++)
            {
                if (position >= expected.Length || batch.ColumnCount != expected[position].Length)
                {
                    throw new InvalidOperationException("Composite batch set shape smoke failed.");
                }

                RequireRow(batch, row, expected[position]);
                position++;
            }
        }

        if (position != expected.Length)
        {
            throw new InvalidOperationException("Composite batch set row count smoke failed.");
        }
    }

    /// <summary>Compares the values and nulls in one logical row.</summary>
    /// <param name="batch">Batch containing the row.</param>
    /// <param name="row">Logical row index.</param>
    /// <param name="expected">Expected values for each column.</param>
    /// <exception cref="InvalidOperationException">A logical value differs.</exception>
    private static void RequireRow(IntegerSetBatch batch, int row, long?[] expected)
    {
        const int bitsPerWord = 64;
        for (var column = 0; column < batch.ColumnCount; column++)
        {
            var input = batch[column];
            var index = input.Selection is { } selection ? selection.Span[row] : row;
            var valid = input.Validity is not { } mask
                || (mask.Span[index / bitsPerWord] & (1UL << (index % bitsPerWord))) != 0;
            long? actual = valid ? input.Values.Span[index] : null;
            if (actual != expected[column])
            {
                throw new InvalidOperationException("Composite batch set value smoke failed.");
            }
        }
    }
}
