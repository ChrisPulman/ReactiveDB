// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Compares two-column integer batch set operations with asynchronous row operations.</summary>
public sealed class IntegerSetWideDifferentialTests
{
    /// <summary>Number of deterministic input pairs.</summary>
    private const int ScenarioCount = 48;

    /// <summary>Number of symbols in each nullable column domain.</summary>
    private const int DomainWidth = 5;

    /// <summary>Offset that supplies negative and positive values around null.</summary>
    private const int DomainMidpoint = 2;

    /// <summary>Maximum generated input length.</summary>
    private const int MaximumRows = 64;

    /// <summary>Interval between empty left inputs.</summary>
    private const int LeftEmptyPeriod = 9;

    /// <summary>Interval between empty right inputs.</summary>
    private const int RightEmptyPeriod = 7;

    /// <summary>Step used to vary input lengths and column values.</summary>
    private const int ValueStride = 3;

    /// <summary>Upper bound for generated batch sizes.</summary>
    private const int BatchWidth = 9;

    /// <summary>Interval between inserted empty batches.</summary>
    private const int EmptyBatchPeriod = 3;

    /// <summary>Verifies all six set forms across nulls, duplicate pairs, and varying batch boundaries.</summary>
    /// <returns>Verification completion.</returns>
    /// <exception cref="ArgumentOutOfRangeException">An unsupported operation was requested.</exception>
    [Test]
    public async Task DeterministicTwoColumnBatchesMatchRowOperations()
    {
        for (var scenario = 0; scenario < ScenarioCount; scenario++)
        {
            var left = CreateValues(scenario, scenario % LeftEmptyPeriod == 0 ? 0 : ((scenario * ValueStride) % MaximumRows) + 1);
            var right = CreateValues(scenario + 1, scenario % RightEmptyPeriod == 0 ? 0 : ((scenario * RightEmptyPeriod) % MaximumRows) + 1);
            var leftBatches = CreateBatches(left, scenario);
            var rightBatches = CreateBatches(right, scenario + 1);
            foreach (var operation in Enum.GetValues<IntegerSetOperation>())
            {
                var expected = operation switch
                {
                    IntegerSetOperation.Union => await AsAsync(left).Union(AsAsync(right)).ToArrayAsync(),
                    IntegerSetOperation.UnionAll => await AsAsync(left).Concat(AsAsync(right)).ToArrayAsync(),
                    IntegerSetOperation.Intersect => await AsAsync(left).Intersect(AsAsync(right)).ToArrayAsync(),
                    IntegerSetOperation.Except => await AsAsync(left).Except(AsAsync(right)).ToArrayAsync(),
                    IntegerSetOperation.IntersectAll => await AsAsync(left).IntersectAll(AsAsync(right)).ToArrayAsync(),
                    IntegerSetOperation.ExceptAll => await AsAsync(left).ExceptAll(AsAsync(right)).ToArrayAsync(),
                    _ => throw new ArgumentOutOfRangeException(nameof(operation)),
                };
                var actual = await IntegerSetWideData.Apply(operation, leftBatches, rightBatches);
                await Assert.That(actual.SequenceEqual(expected)).IsTrue();
            }
        }
    }

    /// <summary>Creates recurring pairs with independent nullable column values.</summary>
    /// <param name="scenario">The deterministic scenario index.</param>
    /// <param name="count">The row count.</param>
    /// <returns>The generated nullable pairs.</returns>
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

    /// <summary>Partitions pairs into varying batches with empty batches between data.</summary>
    /// <param name="values">The source pairs.</param>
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

    /// <summary>Exposes pairs through the existing asynchronous multiset reference path.</summary>
    /// <param name="values">The source pairs.</param>
    /// <returns>An asynchronous sequence preserving source order.</returns>
    private static async IAsyncEnumerable<(int? A, int? B)> AsAsync((int? A, int? B)[] values)
    {
        await Task.CompletedTask;
        foreach (var value in values)
        {
            yield return value;
        }
    }
}
