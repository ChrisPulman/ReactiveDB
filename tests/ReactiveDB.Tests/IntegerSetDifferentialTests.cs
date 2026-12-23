// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Compares integer batch set operations with stable row sequence operations.</summary>
public sealed class IntegerSetDifferentialTests
{
    /// <summary>Number of deterministic input pairs.</summary>
    private const int ScenarioCount = 48;

    /// <summary>Number of distinct source symbols.</summary>
    private const int DomainWidth = 9;

    /// <summary>Offset for negative keys.</summary>
    private const int DomainMidpoint = 4;

    /// <summary>Maximum generated input length.</summary>
    private const int MaximumRows = 64;

    /// <summary>Interval between empty right inputs.</summary>
    private const int RightEmptyPeriod = 7;

    /// <summary>Step through the key domain.</summary>
    private const int ValueStride = 5;

    /// <summary>Upper bound for generated batch sizes.</summary>
    private const int BatchWidth = 9;

    /// <summary>Interval between inserted empty batches.</summary>
    private const int EmptyBatchPeriod = 3;

    /// <summary>Preserves row order, null equality, and duplicate counts across arbitrary batch boundaries.</summary>
    /// <returns>Verification completion.</returns>
    /// <exception cref="ArgumentOutOfRangeException">An unsupported operation was requested.</exception>
    [Test]
    public async Task DeterministicBatchesMatchRowOperations()
    {
        for (var scenario = 0; scenario < ScenarioCount; scenario++)
        {
            var left = CreateValues(scenario, scenario % DomainWidth == 0 ? 0 : ((scenario * ValueStride) % MaximumRows) + 1);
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
                var actual = await IntegerSetData.Apply(operation, leftBatches, rightBatches);
                await Assert.That(actual.SequenceEqual(expected)).IsTrue();
            }
        }
    }

    /// <summary>Creates a narrow arithmetic domain so nulls and duplicates recur.</summary>
    /// <param name="scenario">The deterministic scenario index.</param>
    /// <param name="count">The row count.</param>
    /// <returns>The generated nullable rows.</returns>
    private static int?[] CreateValues(int scenario, int count)
    {
        var values = new int?[count];
        for (var index = 0; index < count; index++)
        {
            var value = (((index * ValueStride) + scenario) % DomainWidth) - DomainMidpoint;
            values[index] = value == 0 ? null : value;
        }

        return values;
    }

    /// <summary>Partitions rows into varying batches with empty batches between data.</summary>
    /// <param name="values">The source rows.</param>
    /// <param name="scenario">The deterministic scenario index.</param>
    /// <returns>Batches preserving source order.</returns>
    private static IntegerBatch[] CreateBatches(int?[] values, int scenario)
    {
        var batches = new List<IntegerBatch> { IntegerSetData.Batch() };
        for (var offset = 0; offset < values.Length;)
        {
            var count = Math.Min(((offset + scenario) % BatchWidth) + 1, values.Length - offset);
            batches.Add(IntegerSetData.Batch(values[offset..(offset + count)]));
            offset += count;
            if ((offset + scenario) % EmptyBatchPeriod == 0)
            {
                batches.Add(IntegerSetData.Batch());
            }
        }

        batches.Add(IntegerSetData.Batch());
        return batches.ToArray();
    }

    /// <summary>Exposes rows through the existing asynchronous multiset reference path.</summary>
    /// <param name="values">The source rows.</param>
    /// <returns>An asynchronous sequence preserving source order.</returns>
    private static async IAsyncEnumerable<int?> AsAsync(int?[] values)
    {
        await Task.CompletedTask;
        foreach (var value in values)
        {
            yield return value;
        }
    }
}
