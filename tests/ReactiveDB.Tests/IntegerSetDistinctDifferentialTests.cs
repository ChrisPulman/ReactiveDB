// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Compares integer batch distinct operations with row-based LINQ operations.</summary>
public sealed class IntegerSetDistinctDifferentialTests
{
    /// <summary>Number of deterministic input scenarios.</summary>
    private const int ScenarioCount = 48;

    /// <summary>Number of nullable values in each column domain.</summary>
    private const int DomainWidth = 5;

    /// <summary>Offset producing negative and positive values around null.</summary>
    private const int DomainMidpoint = 2;

    /// <summary>Maximum number of generated rows.</summary>
    private const int MaximumRows = 64;

    /// <summary>Stride varying input lengths and column values.</summary>
    private const int ValueStride = 3;

    /// <summary>Interval between empty inputs.</summary>
    private const int EmptyInputPeriod = 9;

    /// <summary>Upper bound for generated batch sizes.</summary>
    private const int BatchWidth = 9;

    /// <summary>Interval between inserted empty batches.</summary>
    private const int EmptyBatchPeriod = 3;

    /// <summary>Index of the first column.</summary>
    private const int FirstColumn = 0;

    /// <summary>Index of the second column.</summary>
    private const int SecondColumn = 1;

    /// <summary>Index of the third selected key component.</summary>
    private const int ThirdKeyIndex = 2;

    /// <summary>Verifies full-row and selected-key distinct preserve first encounters across batches.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task DeterministicTwoColumnBatchesMatchRowDistinctOperations()
    {
        int[][] keySelections =
        [
            [FirstColumn],
            [SecondColumn],
            [FirstColumn, SecondColumn],
            [SecondColumn, FirstColumn],
            [FirstColumn, FirstColumn],
            [SecondColumn, FirstColumn, SecondColumn],
        ];

        for (var scenario = 0; scenario < ScenarioCount; scenario++)
        {
            var count = scenario % EmptyInputPeriod == 0 ? 0 : ((scenario * ValueStride) % MaximumRows) + 1;
            var values = CreateValues(scenario, count);
            var batches = CreateBatches(values, scenario);
            var expected = await AsAsync(values).Distinct().ToArrayAsync();
            var actual = await IntegerSetWideData.Read(batches.ToAsyncEnumerable().DistinctBatchesAsync(CancellationToken.None));
            await Assert.That(actual.SequenceEqual(expected)).IsTrue();

            foreach (var keys in keySelections)
            {
                var expectedBy = await AsAsync(values).DistinctBy(row => CreateKey(row, keys)).ToArrayAsync();
                var actualBy = await IntegerSetWideData.Read(batches.ToAsyncEnumerable().DistinctByBatchesAsync(keys.AsMemory(), CancellationToken.None));
                await Assert.That(actualBy.SequenceEqual(expectedBy)).IsTrue();
            }
        }
    }

    /// <summary>Creates recurring pairs with independently varying nullable values.</summary>
    /// <param name="scenario">The deterministic scenario index.</param>
    /// <param name="count">The number of rows.</param>
    /// <returns>Rows containing duplicate pairs and duplicate individual keys.</returns>
    private static (int? A, int? B)[] CreateValues(int scenario, int count)
    {
        var values = new (int? A, int? B)[count];
        for (var index = 0; index < count; index++)
        {
            var first = ((index + scenario) % DomainWidth) - DomainMidpoint;
            var second = (((index / DomainWidth) + (scenario * ValueStride)) % DomainWidth) - DomainMidpoint;
            values[index] = (first == 0 ? null : first, second == 0 ? null : second);
        }

        return values;
    }

    /// <summary>Projects selected columns into a structurally comparable reference key.</summary>
    /// <param name="row">The source row.</param>
    /// <param name="keys">The selected column indices.</param>
    /// <returns>A key retaining selection order and repeated columns.</returns>
    private static (int? First, int? Second, int? Third) CreateKey((int? A, int? B) row, int[] keys)
    {
        var first = keys[FirstColumn] == FirstColumn ? row.A : row.B;
        int? second = null;
        int? third = null;
        if (keys.Length > SecondColumn)
        {
            second = keys[SecondColumn] == FirstColumn ? row.A : row.B;
        }

        if (keys.Length > ThirdKeyIndex)
        {
            third = keys[ThirdKeyIndex] == FirstColumn ? row.A : row.B;
        }

        return (first, second, third);
    }

    /// <summary>Exposes rows through the asynchronous LINQ reference path.</summary>
    /// <param name="values">The source rows.</param>
    /// <returns>An asynchronous sequence preserving input order.</returns>
    private static async IAsyncEnumerable<(int? A, int? B)> AsAsync((int? A, int? B)[] values)
    {
        await Task.CompletedTask;
        foreach (var value in values)
        {
            yield return value;
        }
    }

    /// <summary>Partitions rows into varying batches with surrounding and interleaved empty batches.</summary>
    /// <param name="values">The source rows.</param>
    /// <param name="scenario">The deterministic scenario index.</param>
    /// <returns>Batches preserving source order.</returns>
    private static IntegerSetBatch[] CreateBatches((int? A, int? B)[] values, int scenario)
    {
        var batches = new List<IntegerSetBatch> { IntegerSetWideData.Pair() };
        for (var offset = 0; offset < values.Length;)
        {
            var count = Math.Min(((offset + scenario) % BatchWidth) + 1, values.Length - offset);
            batches.Add(IntegerSetWideData.Pair(values[offset..(offset + count)]));
            offset += count;
            if ((offset + scenario) % EmptyBatchPeriod == 0)
            {
                batches.Add(IntegerSetWideData.Pair());
            }
        }

        batches.Add(IntegerSetWideData.Pair());
        return batches.ToArray();
    }
}
